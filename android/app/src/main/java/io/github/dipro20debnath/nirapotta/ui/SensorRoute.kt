package io.github.dipro20debnath.nirapotta.ui

import android.Manifest
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.ui.platform.LocalContext
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.ContextCompat
import androidx.core.net.toUri
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.compose.currentStateAsState
import io.github.dipro20debnath.nirapotta.core.data.SettingsRepository
import io.github.dipro20debnath.nirapotta.core.model.UserSettings
import io.github.dipro20debnath.nirapotta.sensors.AppUsage
import io.github.dipro20debnath.nirapotta.sensors.SensorWatchService
import kotlinx.coroutines.launch

/**
 * The watch as the screens see it, and the one place that starts it from the app: whenever the
 * switch is on, the screen is showing and it does not run (first turned on, or ended by a battery saver).
 */
@Composable
fun rememberSensorWatch(settings: UserSettings?, repository: SettingsRepository): SensorWatchState {
    val context = LocalContext.current
    val live by SensorWatchService.live.collectAsState()
    val history = remember(repository) { repository.sensorHistory }
    val recent by history.collectAsState(initial = emptyList())
    val lifecycle by LocalLifecycleOwner.current.lifecycle.currentStateAsState()
    val resumed = lifecycle.isAtLeast(Lifecycle.State.RESUMED)
    val on = settings?.mayWatchSensors == true
    val running = live != null
    LaunchedEffect(on, running, resumed) {
        if (on && !running && resumed) SensorWatchService.start(context.applicationContext)
    }
    // Both are changed in Settings: read again on every return.
    val (access, notify) = remember(resumed) { AppUsage(context).hasAccess() to NotificationManagerCompat.from(context).areNotificationsEnabled() }
    return SensorWatchState(on, live, recent, access, notify)
}

@Composable
fun SensorRoute(state: SensorWatchState, repository: SettingsRepository, onBack: () -> Unit) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    fun turn(on: Boolean) {
        scope.launch { SensorWatchService.turn(context.applicationContext, on) }
    }
    // Turned on whatever the answer: without it there is no pop-up, but the list still works, and the screen says so.
    val askToNotify = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { turn(true) }
    SensorScreen(
        state = state,
        onBack = onBack,
        onTurn = { on ->
            val ask = on && Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU &&
                ContextCompat.checkSelfPermission(context, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED
            if (ask) askToNotify.launch(Manifest.permission.POST_NOTIFICATIONS) else turn(on)
        },
        onOpenUsageAccess = {
            // Straight to Nirapotta's own switch where the phone allows it, else the list of apps.
            val own = Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS, "package:${context.packageName}".toUri())
            open(context, own, Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS), Intent(Settings.ACTION_SETTINGS))
        },
        onOpenNotificationSettings = {
            open(context, Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, context.packageName), Intent(Settings.ACTION_SETTINGS))
        },
        onOpenPrivacySettings = { open(context, Intent(Settings.ACTION_PRIVACY_SETTINGS), Intent(Settings.ACTION_SETTINGS)) },
        onClear = { scope.launch { repository.clearSensorHistory() } },
    )
}

private fun open(context: Context, vararg choices: Intent) {
    for (intent in choices) {
        try {
            context.startActivity(intent)
            return
        } catch (_: ActivityNotFoundException) {
            // Some makers leave a settings page out: try the next.
        } catch (_: SecurityException) {
        }
    }
}
