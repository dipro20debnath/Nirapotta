package io.github.dipro20debnath.nirapotta.background

import android.content.Context
import androidx.work.CoroutineWorker
import androidx.work.ExistingPeriodicWorkPolicy
import androidx.work.PeriodicWorkRequestBuilder
import androidx.work.WorkManager
import androidx.work.WorkerParameters
import io.github.dipro20debnath.nirapotta.core.data.EventLog
import io.github.dipro20debnath.nirapotta.core.data.SettingsRepository
import io.github.dipro20debnath.nirapotta.core.model.ChangeWindow
import io.github.dipro20debnath.nirapotta.core.rules.NotificationPolicy
import io.github.dipro20debnath.nirapotta.core.scanner.AppInventory
import kotlinx.coroutines.flow.first
import java.util.concurrent.TimeUnit

/**
 * Every 15 minutes (Android's minimum for periodic work): find apps installed or updated
 * since the last run, judge only those, and notify for high or critical findings
 * (NotificationPolicy: one per app, at most three per run, the same app once a day).
 * Android 8+ does not deliver "app installed" broadcasts to other apps, so polling is the
 * supported way. The first run only records a baseline, so existing apps never notify.
 */
class NewAppWorker(context: Context, params: WorkerParameters) : CoroutineWorker(context, params) {

    override suspend fun doWork(): Result {
        val settings = SettingsRepository(applicationContext)
        val now = System.currentTimeMillis()
        val since = settings.lastAppCheck()
        if (!settings.settings.first().mayScan || since == null) {
            settings.setLastAppCheck(now)
            return Result.success()
        }
        val inventory = AppInventory(applicationContext)
        val changed = ChangeWindow.changedSince(inventory.stamps(), since)
        if (changed.isNotEmpty()) {
            val result = AppAnalyzer(applicationContext).analyze(inventory.scan(changed))
            // The log is the record, so every risky new app goes in, notified or not.
            val log = EventLog(applicationContext)
            result.assessment.findings.filter { it.worthNotifying }.forEach {
                log.append("alert.new-app", it.rule.severity, "${it.app?.packageName} ${it.rule.id}")
            }
            val notifier = RiskNotifier(applicationContext)
            if (notifier.canNotify()) {
                val recent = NotificationPolicy.decode(settings.recentNotifications())
                val plan = NotificationPolicy.plan(result.assessment.findings, recent, now)
                notifier.show(plan)
                settings.setRecentNotifications(NotificationPolicy.encode(plan.recent))
            }
        }
        settings.setLastAppCheck(now)
        return Result.success()
    }

    companion object {
        private const val NAME = "new-app-check"

        /** Idempotent: KEEP leaves an already scheduled check alone. */
        fun schedule(context: Context) {
            val request = PeriodicWorkRequestBuilder<NewAppWorker>(15, TimeUnit.MINUTES).build()
            WorkManager.getInstance(context).enqueueUniquePeriodicWork(NAME, ExistingPeriodicWorkPolicy.KEEP, request)
        }

        /** Called when the user withdraws consent. */
        fun cancel(context: Context) {
            WorkManager.getInstance(context).cancelUniqueWork(NAME)
        }
    }
}
