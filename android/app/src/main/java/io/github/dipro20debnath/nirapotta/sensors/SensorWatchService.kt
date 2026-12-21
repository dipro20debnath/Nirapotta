package io.github.dipro20debnath.nirapotta.sensors

import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.IBinder
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import io.github.dipro20debnath.nirapotta.core.data.EventLog
import io.github.dipro20debnath.nirapotta.core.data.SettingsRepository
import io.github.dipro20debnath.nirapotta.core.model.SensorChanges
import io.github.dipro20debnath.nirapotta.core.model.SensorUse
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch

/**
 * Decision 044: the camera and microphone watch while Nirapotta is closed. A foreground service
 * (type specialUse) because Android tells only a running app that the camera was opened, and
 * ends idle ones; its lasting notification is the honest sign that it runs, with "Turn off" on it.
 * It ends itself as soon as the user turns the switch off or withdraws consent.
 */
class SensorWatchService : Service() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Default)
    private val settings by lazy { SettingsRepository(this) }
    private val notifier by lazy { SensorNotifier(this) }
    private var signals: SensorSignals? = null

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        try {
            val type = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE else 0
            ServiceCompat.startForeground(this, SensorNotifier.WATCH_ID, notifier.watching(live.value.orEmpty()), type)
        } catch (_: IllegalStateException) {
            // Android 12+: restarted at a moment when apps may not start one. The next time the app opens will.
            stopSelf()
            return START_NOT_STICKY
        }
        if (intent?.action == ACTION_TURN_OFF) {
            scope.launch { turn(this@SensorWatchService, false) } // the collector below then stops the service
        }
        if (signals == null) begin()
        return START_STICKY
    }

    private fun begin() {
        notifier.clearUse() // left over if the process was ended while something was in use
        val usage = AppUsage(this)
        signals = SensorSignals(this, usage::guess, ::changed).also { it.start() }
        _live.value = emptyList()
        scope.launch {
            settings.trimSensorHistory()
            settings.settings.first { !it.mayWatchSensors }
            stopSelf()
        }
    }

    private fun changed(changes: SensorChanges, current: List<SensorUse>, baseline: Boolean) {
        _live.value = current
        if (changes.finished.isNotEmpty()) scope.launch { settings.addSensorUses(changes.finished) }
        notifier.update(current)
        if (!baseline) notifier.show(changes, current)
    }

    override fun onDestroy() {
        signals?.stop()
        signals = null
        _live.value = null
        notifier.clearUse()
        scope.cancel()
        super.onDestroy()
    }

    companion object {
        const val ACTION_TURN_OFF = "io.github.dipro20debnath.nirapotta.SENSOR_WATCH_OFF"

        private val _live = MutableStateFlow<List<SensorUse>?>(null)

        /** What is in use now; null while the watch is not running. */
        val live: StateFlow<List<SensorUse>?> = _live.asStateFlow()

        /** Does nothing if it already runs. Call when the app is on the screen, or from the start-up broadcast. */
        fun start(context: Context) {
            try {
                ContextCompat.startForegroundService(context, Intent(context, SensorWatchService::class.java))
            } catch (_: IllegalStateException) {
                // Android 12+ refuses this from the background; it starts when the app is opened.
            }
        }

        suspend fun turn(context: Context, on: Boolean) {
            SettingsRepository(context).setSensorWatch(on)
            EventLog(context.applicationContext).append(if (on) "sensor-watch.on" else "sensor-watch.off", "info", "")
        }
    }
}

/** After the phone restarts or the app is updated, the watch goes on if the user had turned it on. */
class SensorWatchRestart : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        if (intent.action != Intent.ACTION_BOOT_COMPLETED && intent.action != Intent.ACTION_MY_PACKAGE_REPLACED) return
        val pending = goAsync()
        CoroutineScope(Dispatchers.Default).launch {
            try {
                if (SettingsRepository(context).settings.first().mayWatchSensors) SensorWatchService.start(context.applicationContext)
            } finally {
                pending.finish()
            }
        }
    }
}
