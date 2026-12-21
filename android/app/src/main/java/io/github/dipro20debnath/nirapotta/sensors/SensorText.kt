package io.github.dipro20debnath.nirapotta.sensors

import android.content.Context
import android.content.pm.PackageManager
import android.text.format.DateFormat
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.core.model.Guess
import io.github.dipro20debnath.nirapotta.core.model.GuessReason
import io.github.dipro20debnath.nirapotta.core.model.Sensor
import java.util.Date

/** The words shared by the notification and the screens, so both say the same thing. */
object SensorText {
    fun devices(ctx: Context, sensors: Collection<Sensor>): String = ctx.getString(
        when {
            sensors.toSet().size > 1 -> R.string.sensor_both
            Sensor.Camera in sensors -> R.string.sensor_camera
            else -> R.string.sensor_microphone
        },
    )

    /** "Probably WhatsApp", or why nobody is named. Never without "probably". */
    fun who(ctx: Context, guess: Guess): String = when (guess.reason) {
        GuessReason.OnScreen -> ctx.getString(R.string.sensor_probably, label(ctx, guess.packageName!!))
        GuessReason.InBackground -> ctx.getString(R.string.sensor_probably_background, label(ctx, guess.packageName!!))
        GuessReason.Unknown -> ctx.getString(R.string.sensor_unknown)
        GuessReason.NoAccess -> ctx.getString(R.string.sensor_no_access)
    }

    fun label(ctx: Context, packageName: String): String = try {
        val pm = ctx.packageManager
        pm.getApplicationInfo(packageName, 0).loadLabel(pm).toString()
    } catch (_: PackageManager.NameNotFoundException) {
        packageName // uninstalled since
    }

    fun time(ctx: Context, millis: Long): String = DateFormat.getTimeFormat(ctx).format(Date(millis))

    fun duration(ctx: Context, millis: Long): String {
        val minutes = (millis / 60_000).toInt()
        return when {
            minutes < 1 -> ctx.getString(R.string.sensor_duration_short)
            minutes < 60 -> ctx.resources.getQuantityString(R.plurals.sensor_duration_minutes, minutes, minutes)
            else -> ctx.getString(R.string.sensor_duration_hours, minutes / 60, minutes % 60)
        }
    }
}
