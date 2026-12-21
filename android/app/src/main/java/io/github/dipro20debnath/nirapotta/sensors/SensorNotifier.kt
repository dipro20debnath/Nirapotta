package io.github.dipro20debnath.nirapotta.sensors

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.view.View
import android.widget.RemoteViews
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.ContextCompat
import io.github.dipro20debnath.nirapotta.MainActivity
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.background.AppAnalyzer
import io.github.dipro20debnath.nirapotta.background.RiskNotifier
import io.github.dipro20debnath.nirapotta.core.model.Sensor
import io.github.dipro20debnath.nirapotta.core.model.SensorChanges
import io.github.dipro20debnath.nirapotta.core.model.SensorUse
import io.github.dipro20debnath.nirapotta.core.scanner.AppInventory

/**
 * Two notifications (decision 044): the lasting, silent one Android requires while the watch runs,
 * and the pop-up when a use begins. The pop-up makes no sound, and its badge moves for about four
 * seconds (docs/MOTION.md). When the use ends the same notification says for how long, without
 * popping up again. Drawn by Android itself, so no "display over other apps" permission.
 */
class SensorNotifier(context: Context) {
    private val app = context.applicationContext

    // The app's own language on Android 10-12 too, where only activities get it by themselves.
    private val ctx get() = ContextCompat.getContextForLanguage(app)
    private val analyzer by lazy { AppAnalyzer(app) }

    companion object {
        const val WATCH_ID = 2
        const val USE_ID = 3
        const val EXTRA_OPEN_SENSORS = "open_sensors"
        const val CHANNEL_WATCH = "sensor_watch"
        const val CHANNEL_USE = "sensor_use"
        private const val FINISHED_STAYS_MILLIS = 10 * 60_000L
    }

    private fun ensureChannels() {
        val c = ctx
        app.getSystemService(NotificationManager::class.java)?.createNotificationChannels(
            listOf(
                NotificationChannel(CHANNEL_WATCH, c.getString(R.string.sensor_channel_watch), NotificationManager.IMPORTANCE_LOW).apply {
                    description = c.getString(R.string.sensor_channel_watch_desc)
                    setShowBadge(false)
                },
                NotificationChannel(CHANNEL_USE, c.getString(R.string.sensor_channel_use), NotificationManager.IMPORTANCE_HIGH).apply {
                    description = c.getString(R.string.sensor_channel_use_desc)
                    // Pops up, but no sound or vibration: a camera turning on is not an alarm, and may be a call.
                    setSound(null, null)
                    enableVibration(false)
                    setShowBadge(false)
                },
            ),
        )
    }

    /** The lasting notification of the foreground service. */
    fun watching(current: List<SensorUse>): Notification {
        ensureChannels()
        val c = ctx
        val off = PendingIntent.getService(
            app, 0, Intent(app, SensorWatchService::class.java).setAction(SensorWatchService.ACTION_TURN_OFF), PendingIntent.FLAG_IMMUTABLE,
        )
        return NotificationCompat.Builder(app, CHANNEL_WATCH)
            .setSmallIcon(R.drawable.ic_launcher_foreground)
            .setContentTitle(c.getString(R.string.sensor_watch_on))
            .setContentText(
                if (current.isEmpty()) c.getString(R.string.sensor_none_now)
                else c.getString(R.string.sensor_now_using, SensorText.devices(c, current.map { it.sensor })),
            )
            .setOngoing(true)
            .setSilent(true)
            .setCategory(NotificationCompat.CATEGORY_SERVICE)
            .setContentIntent(openScreen())
            .addAction(0, c.getString(R.string.sensor_turn_off), off)
            .build()
    }

    fun update(current: List<SensorUse>) = post(WATCH_ID, watching(current))

    fun show(changes: SensorChanges, current: List<SensorUse>) {
        // Something is on: say so, even if another use ended in the same moment.
        if (changes.started.isNotEmpty()) return post(USE_ID, use(current, on = true, popUp = true))
        // The microphone went off but the camera is still on: keep saying what is on, quietly.
        if (current.isNotEmpty()) return post(USE_ID, use(current, on = true, popUp = false))
        if (changes.finished.isEmpty()) return
        // A use that began and ended before it could be shown still pops up once.
        post(USE_ID, use(changes.finished, on = false, popUp = changes.unseen.isNotEmpty()))
    }

    fun clearUse() = NotificationManagerCompat.from(app).cancel(USE_ID)

    private fun use(uses: List<SensorUse>, on: Boolean, popUp: Boolean): Notification {
        ensureChannels()
        val c = ctx
        val sensors = uses.map { it.sensor }.toSet()
        val title = c.getString(if (on) R.string.sensor_turned_on else R.string.sensor_turned_off, SensorText.devices(c, sensors))
        val who = if (uses.any { isStalkerware(it.guess.packageName) }) {
            c.getString(R.string.notif_discreet_text) // like every stalkerware notification: a watching app learns nothing
        } else {
            uses.map { SensorText.who(c, it.guess) }.distinct().joinToString(" · ")
        }
        val since = uses.minOf { it.startMillis }
        val timing = if (on) {
            c.getString(R.string.sensor_since, SensorText.time(c, since))
        } else {
            c.getString(R.string.sensor_was_on_for, SensorText.duration(c, uses.maxOf { it.durationMillis!! }))
        }
        val text = "$who · $timing"
        val public = NotificationCompat.Builder(app, CHANNEL_USE).setSmallIcon(icon(sensors)).setContentTitle(title).build()
        val view = view(sensors, on, title, text)
        return NotificationCompat.Builder(app, CHANNEL_USE)
            .setSmallIcon(icon(sensors))
            // Also as plain fields: watches, cars and TalkBack read these.
            .setContentTitle(title)
            .setContentText(text)
            .setStyle(NotificationCompat.DecoratedCustomViewStyle())
            .setCustomContentView(view)
            .setCustomHeadsUpContentView(view)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setCategory(NotificationCompat.CATEGORY_STATUS)
            .setVisibility(NotificationCompat.VISIBILITY_PRIVATE) // the lock screen says what, not who
            .setPublicVersion(public)
            .setContentIntent(openScreen())
            .setWhen(if (on) since else uses.maxOf { it.endMillis!! })
            .setAutoCancel(true)
            .setSilent(!popUp)
            .apply { if (!on) setTimeoutAfter(FINISHED_STAYS_MILLIS) }
            .build()
    }

    /** Android draws a notification from a fixed set of views; a progress bar's drawable is the one that may move. */
    private fun view(sensors: Set<Sensor>, on: Boolean, title: String, text: String) = RemoteViews(app.packageName, R.layout.notification_sensor).apply {
        val moving = when {
            !on -> 0
            sensors.size > 1 -> R.id.badge_both
            Sensor.Camera in sensors -> R.id.badge_camera
            else -> R.id.badge_microphone
        }
        for (id in intArrayOf(R.id.badge_both, R.id.badge_camera, R.id.badge_microphone)) setViewVisibility(id, if (id == moving) View.VISIBLE else View.GONE)
        setViewVisibility(R.id.badge_off, if (on) View.GONE else View.VISIBLE)
        if (!on) setImageViewResource(R.id.badge_off, if (Sensor.Camera in sensors) R.drawable.sensor_camera_off else R.drawable.sensor_microphone_off)
        setTextViewText(R.id.title, title)
        setTextViewText(R.id.text, text)
    }

    private fun icon(sensors: Set<Sensor>) = if (Sensor.Camera in sensors) R.drawable.ic_sensor_camera else R.drawable.ic_sensor_microphone

    private fun isStalkerware(packageName: String?): Boolean =
        packageName != null && AppInventory(app).scan(setOf(packageName)).any(analyzer::isStalkerware)

    private fun openScreen(): PendingIntent = PendingIntent.getActivity(
        app, USE_ID,
        Intent(app, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP).putExtra(EXTRA_OPEN_SENSORS, true),
        PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE,
    )

    private fun post(id: Int, n: Notification) {
        if (!RiskNotifier(app).canNotify()) return
        try {
            NotificationManagerCompat.from(app).notify(id, n)
        } catch (_: SecurityException) {
            // Permission revoked between the check and the call.
        }
    }
}
