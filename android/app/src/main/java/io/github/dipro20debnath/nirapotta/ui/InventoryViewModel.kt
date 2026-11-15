package io.github.dipro20debnath.nirapotta.ui

import android.app.Application
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import io.github.dipro20debnath.nirapotta.core.model.InstalledApp
import io.github.dipro20debnath.nirapotta.core.model.IocMatch
import io.github.dipro20debnath.nirapotta.core.model.MfsMatch
import io.github.dipro20debnath.nirapotta.core.rules.Assessment
import io.github.dipro20debnath.nirapotta.core.rules.RiskEngine
import io.github.dipro20debnath.nirapotta.core.rules.RuleSet
import io.github.dipro20debnath.nirapotta.core.scanner.AppInventory
import io.github.dipro20debnath.nirapotta.core.scanner.IndicatorLoader
import io.github.dipro20debnath.nirapotta.core.scanner.MfsReferenceLoader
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

    /** Rules ship in the APK (data/rules/android.json → assets/rules/android.json). */
    private val engine by lazy {
        RiskEngine(RuleSet.parse(app.assets.open("rules/android.json").bufferedReader().use { it.readText() }))
    }
    private val _state = MutableStateFlow<InventoryState>(InventoryState.Idle)
    val state: StateFlow<InventoryState> = _state.asStateFlow()

    fun scan() {
        if (_state.value == InventoryState.Scanning) return
        _state.value = InventoryState.Scanning
        viewModelScope.launch {
            val start = System.currentTimeMillis()
            val done = withContext(Dispatchers.Default) {
                val iocs = IndicatorLoader.load(getApplication())
                val mfs = MfsReferenceLoader.load(getApplication())
                val apps = inventory.scan()
                val matches = apps.mapNotNull { app -> iocs.match(app)?.let { app.packageName to it } }.toMap()
                val lookalikes = apps.mapNotNull { app -> mfs.check(app)?.let { app.packageName to it } }.toMap()
                InventoryState.Done(apps, matches, engine.assess(apps, matches, lookalikes), System.currentTimeMillis() - start, lookalikes)
            }
            _state.value = done
        }
    }
}
