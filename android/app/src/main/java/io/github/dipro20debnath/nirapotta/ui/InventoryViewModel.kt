package io.github.dipro20debnath.nirapotta.ui

import android.app.Application
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import io.github.dipro20debnath.nirapotta.core.model.InstalledApp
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
    data class Done(val apps: List<InstalledApp>, val tookMillis: Long) : InventoryState
}

/** Holds the last scan so it survives rotation; scanning runs off the main thread. */
class InventoryViewModel(app: Application) : AndroidViewModel(app) {
    private val inventory = AppInventory(app)
    private val _state = MutableStateFlow<InventoryState>(InventoryState.Idle)
    val state: StateFlow<InventoryState> = _state.asStateFlow()

    fun scan() {
        if (_state.value == InventoryState.Scanning) return
        _state.value = InventoryState.Scanning
        viewModelScope.launch {
            val start = System.currentTimeMillis()
            val apps = withContext(Dispatchers.Default) { inventory.scan() }
            _state.value = InventoryState.Done(apps, System.currentTimeMillis() - start)
        }
    }
}
