package io.github.dipro20debnath.nirapotta.background

import android.Manifest
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationChannelGroup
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
import io.github.dipro20debnath.nirapotta.core.rules.NotificationPolicy

/**
 * Notifications for risky new or updated apps, on two channels (critical, high) so people
 * can silence one without losing the other. Text follows docs/ALERT_COPY.md. The lock
 * screen never shows what was found, and stalkerware notifications never say it anywhere.
 */
class RiskNotifier(context: Context) {
    private val ctx = context.applicationContext
    private val manager get() = ctx.getSystemService(NotificationManager::class.java)

    companion object {
        const val EXTRA_FOCUS_PACKAGE = "focus_package"
        private const val GROUP = "security_alerts"
        private const val SUMMARY_ID = 1
    }

    fun ensureChannels() {
        val m = manager ?: return
        m.createNotificationChannelGroup(NotificationChannelGroup(GROUP, ctx.getString(R.string.notif_group)))
        m.createNotificationChannels(
            listOf(
                NotificationChannel(NotificationPolicy.CHANNEL_CRITICAL, ctx.getString(R.string.notif_channel_critical), NotificationManager.IMPORTANCE_HIGH).apply {
                    description = ctx.getString(R.string.notif_channel_critical_desc)
                    group = GROUP
                    lockscreenVisibility = Notification.VISIBILITY_PRIVATE
                },
                NotificationChannel(NotificationPolicy.CHANNEL_HIGH, ctx.getString(R.string.notif_channel_high), NotificationManager.IMPORTANCE_DEFAULT).apply {
                    description = ctx.getString(R.string.notif_channel_high_desc)
                    group = GROUP
                    lockscreenVisibility = Notification.VISIBILITY_PRIVATE
                },
            ),
        )
        m.deleteNotificationChannel(NotificationPolicy.LEGACY_CHANNEL)
    }

    fun canNotify(): Boolean =
        Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU ||
            ContextCompat.checkSelfPermission(ctx, Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED

    /** Shows the plan's notifications; [NotificationPolicy.Plan.held] more become one summary. */
    fun show(plan: NotificationPolicy.Plan) {
        if (!canNotify() || (plan.show.isEmpty() && plan.held == 0)) return
        ensureChannels()
        plan.show.forEach(::notify)
        if (plan.held > 0) {
            post(
                SUMMARY_ID,
                base(NotificationPolicy.CHANNEL_HIGH, openApp(null, SUMMARY_ID))
                    .setContentTitle(ctx.resources.getQuantityString(R.plurals.notif_summary_title, plan.held, plan.held))
                    .setContentText(ctx.getString(R.string.notif_discreet_text))
                    .build(),
            )
        }
    }

    private fun notify(finding: Finding) {
        val app = finding.app ?: return
        val channel = NotificationPolicy.channelFor(finding.rule.level) ?: return
        val id = app.packageName.hashCode()
        val builder = if (NotificationPolicy.isDiscreet(finding)) {
            // No app name, no rule, no package in the intent: a watching app learns nothing.
            base(channel, openApp(null, id))
                .setContentTitle(ctx.getString(R.string.notif_discreet_title))
                .setContentText(ctx.getString(R.string.notif_discreet_text))
        } else {
            val lang = ctx.resources.configuration.locales[0].language
            val title = finding.rule.title.get(lang)
            base(channel, openApp(app.packageName, id))
                .setContentTitle(ctx.getString(R.string.notif_new_app_title, app.label))
                .setContentText(title)
                .setStyle(NotificationCompat.BigTextStyle().bigText("$title\n${finding.rule.fix.get(lang)}"))
        }
        post(id, builder.build())
    }

    private fun base(channel: String, intent: PendingIntent): NotificationCompat.Builder {
        val public = NotificationCompat.Builder(ctx, channel)
            .setSmallIcon(R.drawable.ic_launcher_foreground)
            .setContentTitle(ctx.getString(R.string.notif_discreet_title))
            .setContentText(ctx.getString(R.string.notif_discreet_text))
            .build()
        return NotificationCompat.Builder(ctx, channel)
            .setSmallIcon(R.drawable.ic_launcher_foreground)
            .setPriority(if (channel == NotificationPolicy.CHANNEL_CRITICAL) NotificationCompat.PRIORITY_HIGH else NotificationCompat.PRIORITY_DEFAULT)
            .setCategory(NotificationCompat.CATEGORY_RECOMMENDATION)
            .setVisibility(NotificationCompat.VISIBILITY_PRIVATE)
            .setPublicVersion(public)
            .setContentIntent(intent)
            .setAutoCancel(true)
    }

    private fun openApp(focusPackage: String?, requestCode: Int): PendingIntent {
        val open = Intent(ctx, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP)
        focusPackage?.let { open.putExtra(EXTRA_FOCUS_PACKAGE, it) }
        return PendingIntent.getActivity(ctx, requestCode, open, PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE)
    }

    private fun post(id: Int, n: Notification) {
        try {
            NotificationManagerCompat.from(ctx).notify(id, n)
        } catch (_: SecurityException) {
            // Permission revoked between the check and the call.
        }
    }
}
