package io.github.dipro20debnath.nirapotta.background

import android.Manifest
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.ContextCompat
import io.github.dipro20debnath.nirapotta.MainActivity
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.core.rules.Finding

/**
 * One notification per risky new or updated app. Text follows docs/ALERT_COPY.md:
 * what happened in the title, what to do in the body, never a guaranteed verdict.
 */
class RiskNotifier(context: Context) {
    private val ctx = context.applicationContext

    companion object {
        const val CHANNEL = "new_app_risk"
        const val EXTRA_FOCUS_PACKAGE = "focus_package"
    }

    fun ensureChannel() {
        val channel = NotificationChannel(CHANNEL, ctx.getString(R.string.notif_channel_new_app), NotificationManager.IMPORTANCE_HIGH).apply {
            description = ctx.getString(R.string.notif_channel_new_app_desc)
        }
        ctx.getSystemService(NotificationManager::class.java)?.createNotificationChannel(channel)
    }

    fun canNotify(): Boolean =
        Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU ||
            ContextCompat.checkSelfPermission(ctx, Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED

    fun notify(finding: Finding) {
        val app = finding.app ?: return
        if (!canNotify()) return
        ensureChannel()
        val lang = ctx.resources.configuration.locales[0].language
        val open = Intent(ctx, MainActivity::class.java)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP)
            .putExtra(EXTRA_FOCUS_PACKAGE, app.packageName)
        val pending = PendingIntent.getActivity(
            ctx, app.packageName.hashCode(), open, PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE,
        )
        val n = NotificationCompat.Builder(ctx, CHANNEL)
            .setSmallIcon(R.drawable.ic_launcher_foreground)
            .setContentTitle(ctx.getString(R.string.notif_new_app_title, app.label))
            .setContentText(finding.rule.title.get(lang))
            .setStyle(NotificationCompat.BigTextStyle().bigText("${finding.rule.title.get(lang)}\n${finding.rule.fix.get(lang)}"))
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setCategory(NotificationCompat.CATEGORY_RECOMMENDATION)
            .setContentIntent(pending)
            .setAutoCancel(true)
            .build()
        try {
            NotificationManagerCompat.from(ctx).notify(app.packageName.hashCode(), n)
        } catch (_: SecurityException) {
            // Permission revoked between the check and the call.
        }
    }
}
