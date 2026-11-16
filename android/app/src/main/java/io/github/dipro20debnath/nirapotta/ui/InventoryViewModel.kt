package io.github.dipro20debnath.nirapotta.ui

import android.app.Application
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

/** Holds the last scan so it survives rotation; scanning runs off the main thread. */
class InventoryViewModel(app: Application) : AndroidViewModel(app) {
    private val inventory = AppInventory(app)

    private val analyzer = AppAnalyzer(app)
    private val _state = MutableStateFlow<InventoryState>(InventoryState.Idle)
    val state: StateFlow<InventoryState> = _state.asStateFlow()

    fun scan() {
        if (_state.value == InventoryState.Scanning) return
        _state.value = InventoryState.Scanning
        viewModelScope.launch {
            val start = System.currentTimeMillis()
            val done = withContext(Dispatchers.Default) {
                val apps = inventory.scan()
                val flags = DeviceChecks.flags(DeviceInspector(getApplication()).facts(), LocalDate.now())
                val r = analyzer.analyze(apps, flags)
                InventoryState.Done(apps, r.iocMatches, r.assessment, System.currentTimeMillis() - start, r.mfsMatches)
            }
            _state.value = done
            val findings = done.assessment.findings
            val worst = findings.maxOfOrNull { it.rule.level.rank }
            val severity = listOf("low", "medium", "high", "critical").getOrNull(worst ?: -1) ?: "info"
            eventLog.append(
                "scan.completed", severity,
                "score=${done.assessment.score}; apps=${done.apps.size}; findings=${findings.joinToString(",") { it.rule.id }}",
            )
            refreshLog()
        }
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
