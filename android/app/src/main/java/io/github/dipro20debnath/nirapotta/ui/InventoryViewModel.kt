package io.github.dipro20debnath.nirapotta.ui

import android.app.Application
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import androidx.core.content.ContextCompat
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import io.github.dipro20debnath.nirapotta.core.data.EventLog
import io.github.dipro20debnath.nirapotta.core.model.ChainStatus
import io.github.dipro20debnath.nirapotta.background.AppAnalyzer
import io.github.dipro20debnath.nirapotta.core.model.DeviceChecks
import io.github.dipro20debnath.nirapotta.core.model.InstalledApp
import io.github.dipro20debnath.nirapotta.core.scanner.DeviceInspector
import java.time.LocalDate
import io.github.dipro20debnath.nirapotta.core.model.IocMatch
import io.github.dipro20debnath.nirapotta.core.model.MfsMatch
import io.github.dipro20debnath.nirapotta.core.rules.Assessment
import io.github.dipro20debnath.nirapotta.core.rules.ScoreChange
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import io.github.dipro20debnath.nirapotta.core.scanner.AppInventory
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

sealed interface InventoryState {
    data object Idle : InventoryState
    data object Scanning : InventoryState
    /** @property iocMatches package name → match against the bundled stalkerware list. */
    data class Done(
        val apps: List<InstalledApp>,
        val iocMatches: Map<String, IocMatch>,
        val assessment: Assessment,
        val tookMillis: Long,
        /** Package name → lookalike of an official MFS or bank app. */
        val mfsMatches: Map<String, MfsMatch> = emptyMap(),
    ) : InventoryState
}

/**
 * What the gauge on the home screen last showed (decision 051). Kept with the scan, so that coming
 * back from another screen or turning the phone repeats nothing, and a new score starts from the old one.
 */
class ShownScore {
    var last: InventoryState.Done? = null

    /** The user asked for the scan that is running, or that has just ended. */
    var asked = false
}

/** "Uninstall" came back from Android's own confirmation: whether the app is really gone. */
data class Removal(val label: String, val removed: Boolean)

/**
 * Holds the last scan so it survives rotation; scanning runs off the main thread.
 *
 * Live score (decision 041): after the first scan, an app installed, updated or removed while
 * the app is open (Android's package broadcasts, registered here, not in the manifest) or
 * while it was in the background (checked when it comes back) starts a quiet rescan: the gauge
 * moves to the new score without the "scanning" screen, and [change] says why.
 */
class InventoryViewModel(app: Application) : AndroidViewModel(app) {
    private val inventory = AppInventory(app)

    private val analyzer = AppAnalyzer(app)
    private val _state = MutableStateFlow<InventoryState>(InventoryState.Idle)
    val state: StateFlow<InventoryState> = _state.asStateFlow()

    val shown = ShownScore()

    private val _change = MutableStateFlow<ScoreChange?>(null)

    /** Why the score last moved by itself; null once the user has read it, or before any change. */
    val change: StateFlow<ScoreChange?> = _change.asStateFlow()

    private val _removal = MutableStateFlow<Removal?>(null)
    val removal: StateFlow<Removal?> = _removal.asStateFlow()

    /** Off when the user withdraws consent: then nothing is rescanned by itself. */
    var mayScan: Boolean = true

    fun scan() {
        if (_state.value == InventoryState.Scanning) return
        _state.value = InventoryState.Scanning
        viewModelScope.launch {
            val done = assess()
            _state.value = done
            _change.value = null
            record(done)
        }
    }

    private suspend fun assess(): InventoryState.Done = withContext(Dispatchers.Default) {
        val start = System.currentTimeMillis()
        val apps = inventory.scan()
        val flags = DeviceChecks.flags(DeviceInspector(getApplication()).facts(), LocalDate.now())
        val r = analyzer.analyze(apps, flags)
        InventoryState.Done(apps, r.iocMatches, r.assessment, System.currentTimeMillis() - start, r.mfsMatches)
    }

    private suspend fun record(done: InventoryState.Done, kind: String = "scan.completed") {
        val findings = done.assessment.findings
        val worst = findings.maxOfOrNull { it.rule.level.rank }
        val severity = listOf("low", "medium", "high", "critical").getOrNull(worst ?: -1) ?: "info"
        eventLog.append(
            kind, severity,
            "score=${done.assessment.score}; apps=${done.apps.size}; findings=${findings.joinToString(",") { it.rule.id }}",
        )
        refreshLog()
    }

    private var pending: Job? = null

    /**
     * Rescans without the "scanning" screen, a moment after the last package change (an update
     * arrives as "removed" then "added"). Only after a first scan, and only with consent.
     */
    fun refreshQuietly(afterMillis: Long = 1_500) {
        val before = _state.value as? InventoryState.Done ?: return
        if (!mayScan) return
        pending?.cancel()
        pending = viewModelScope.launch {
            delay(afterMillis)
            val now = _state.value as? InventoryState.Done ?: return@launch
            val after = assess()
            if (_state.value !== now) return@launch // a full scan started meanwhile
            _state.value = after
            ScoreChange.between(before.assessment, before.apps, after.assessment, after.apps)?.let {
                _change.value = it
                record(after, "score.changed")
            }
        }
    }

    /** When the app comes back: rescan quietly only if the installed apps differ from the last scan. */
    fun refreshIfAppsChanged() {
        val done = _state.value as? InventoryState.Done ?: return
        if (!mayScan) return
        viewModelScope.launch {
            val stamps = withContext(Dispatchers.Default) { inventory.stamps().associate { it.packageName to it.lastUpdateMillis } }
            if (stamps != done.apps.associate { it.packageName to it.lastUpdateMillis }) refreshQuietly(afterMillis = 0)
        }
    }

    fun dismissChange() {
        _change.value = null
    }

    /** Called when Android's uninstall confirmation closes; the app decides by looking, not by the answer. */
    fun uninstallReturned(packageName: String, label: String): Boolean {
        val removed = !inventory.isInstalled(packageName)
        _removal.value = Removal(label, removed)
        if (removed) {
            // The log keeps what was wrong with it (rule ids), not which app: the privacy policy lists package names in the log only for alerts.
            val rules = (_state.value as? InventoryState.Done)?.assessment?.findings?.filter { it.app?.packageName == packageName }?.map { it.rule.id }.orEmpty()
            viewModelScope.launch { eventLog.append("app.uninstalled", "info", "findings=${rules.joinToString(",")}") }
            refreshQuietly(afterMillis = 0)
        }
        return removed
    }

    fun dismissRemoval() {
        _removal.value = null
    }

    private val packages = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) = refreshQuietly()
    }

    init {
        val filter = IntentFilter().apply {
            addAction(Intent.ACTION_PACKAGE_ADDED)
            addAction(Intent.ACTION_PACKAGE_REMOVED)
            addAction(Intent.ACTION_PACKAGE_REPLACED)
            addDataScheme("package")
        }
        // System broadcasts still reach a receiver that other apps cannot send to.
        ContextCompat.registerReceiver(app, packages, filter, ContextCompat.RECEIVER_NOT_EXPORTED)
    }

    override fun onCleared() {
        getApplication<Application>().unregisterReceiver(packages)
    }

    private val eventLog = EventLog(app)
    private val _log = MutableStateFlow<ChainStatus?>(null)

    /** The log's own check, shown on the home screen. */
    val log: StateFlow<ChainStatus?> = _log.asStateFlow()

    fun refreshLog() {
        viewModelScope.launch { _log.value = eventLog.verify() }
    }

    suspend fun exportLog(appVersion: String): String = eventLog.export(appVersion)
}
