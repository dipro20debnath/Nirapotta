package io.github.dipro20debnath.nirapotta.sensors

import android.Manifest
import android.app.AppOpsManager
import android.app.usage.UsageEvents
import android.app.usage.UsageStatsManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Process
import io.github.dipro20debnath.nirapotta.core.model.Guess
import io.github.dipro20debnath.nirapotta.core.model.Sensor
import io.github.dipro20debnath.nirapotta.core.model.SensorAttribution
import io.github.dipro20debnath.nirapotta.core.model.UsageEvent

/**
 * Who is probably using the camera or microphone (decision 044). Reads Android's usage events
 * only at the moment a use begins, only with Usage Access, and keeps nothing but the answer.
 */
class AppUsage(context: Context) {
    private val ctx = context.applicationContext

    /** Usage Access is a switch in Settings, not a dialog: ask Android how it stands. */
    fun hasAccess(): Boolean {
        val ops = ctx.getSystemService(AppOpsManager::class.java) ?: return false
        return when (ops.unsafeCheckOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS, Process.myUid(), ctx.packageName)) {
            AppOpsManager.MODE_ALLOWED -> true
            AppOpsManager.MODE_DEFAULT -> ctx.checkSelfPermission(Manifest.permission.PACKAGE_USAGE_STATS) == PackageManager.PERMISSION_GRANTED
            else -> false
        }
    }

    fun guess(sensor: Sensor): Guess {
        val permission = when (sensor) {
            Sensor.Camera -> Manifest.permission.CAMERA
            Sensor.Microphone -> Manifest.permission.RECORD_AUDIO
        }
        val pm = ctx.packageManager
        return SensorAttribution.guess(if (hasAccess()) events() else null, homeScreens() + ctx.packageName) {
            pm.checkPermission(permission, it) == PackageManager.PERMISSION_GRANTED
        }
    }

    private fun homeScreens(): Set<String> =
        ctx.packageManager.queryIntentActivities(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME), PackageManager.MATCH_DEFAULT_ONLY)
            .mapTo(mutableSetOf()) { it.activityInfo.packageName }

    private fun events(): List<UsageEvent> {
        val now = System.currentTimeMillis()
        val query = try {
            ctx.getSystemService(UsageStatsManager::class.java)?.queryEvents(now - LOOK_BACK_MILLIS, now)
        } catch (_: SecurityException) {
            null
        } ?: return emptyList()
        val out = mutableListOf<UsageEvent>()
        val e = UsageEvents.Event()
        while (query.getNextEvent(e)) {
            val kind = when (e.eventType) {
                UsageEvents.Event.ACTIVITY_RESUMED -> UsageEvent.Kind.Resumed
                UsageEvents.Event.ACTIVITY_PAUSED, UsageEvents.Event.ACTIVITY_STOPPED -> UsageEvent.Kind.Paused
                UsageEvents.Event.FOREGROUND_SERVICE_START -> UsageEvent.Kind.ServiceStarted
                UsageEvents.Event.FOREGROUND_SERVICE_STOP -> UsageEvent.Kind.ServiceStopped
                UsageEvents.Event.DEVICE_SHUTDOWN, UsageEvents.Event.DEVICE_STARTUP -> UsageEvent.Kind.DeviceRestarted
                else -> null
            } ?: continue
            out += UsageEvent(e.packageName.orEmpty(), e.className.orEmpty(), kind, e.timeStamp)
        }
        return out
    }

    private companion object {
        /** An app can stay on the screen, or record in the background, for hours before it opens the camera. */
        const val LOOK_BACK_MILLIS = 12 * 3_600_000L
    }
}
