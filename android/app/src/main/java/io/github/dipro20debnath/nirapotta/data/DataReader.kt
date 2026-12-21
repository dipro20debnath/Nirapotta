package io.github.dipro20debnath.nirapotta.data

import android.app.usage.NetworkStats
import android.app.usage.NetworkStatsManager
import android.content.Context
import android.content.pm.PackageManager
import android.graphics.drawable.Drawable
import android.net.ConnectivityManager
import android.os.RemoteException
import android.util.Log
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.core.model.AppData
import io.github.dipro20debnath.nirapotta.core.model.DataPeriod
import io.github.dipro20debnath.nirapotta.core.model.DataSample
import io.github.dipro20debnath.nirapotta.core.model.DataUse
import java.time.ZoneId

/** @property packageName null when no single app is behind it. */
data class DataRow(val data: AppData, val label: String, val packageName: String?, val icon: Drawable? = null)

/**
 * Decision 045: how much internet data each app used, from the count Android itself keeps (the
 * one behind Settings → Data usage). Needs Usage Access. Amounts only: Android does not say, and
 * Nirapotta does not see, what was sent or to where. Nothing is stored.
 */
class DataReader(context: Context) {
    private val ctx = context.applicationContext

    /** Blocking; null when Android gives no count (Usage Access taken away meanwhile, or its own error). */
    fun read(period: DataPeriod, nowMillis: Long = System.currentTimeMillis()): List<AppData>? {
        val stats = ctx.getSystemService(NetworkStatsManager::class.java) ?: return null
        val from = period.startMillis(nowMillis, ZoneId.systemDefault())
        return try {
            // Half a count would look like a whole one, so both networks or nothing.
            val mobile = samples(stats, mobile = true, from, nowMillis) ?: return null
            val wifi = samples(stats, mobile = false, from, nowMillis) ?: return null
            DataUse.perApp(mobile + wifi)
        } catch (_: SecurityException) {
            null
        } catch (e: RemoteException) {
            Log.w("Nirapotta", "data usage could not be read", e)
            null
        }
    }

    private fun samples(stats: NetworkStatsManager, mobile: Boolean, from: Long, to: Long): List<DataSample>? {
        // Android 10+: null means every SIM; an app may not read the SIM's own number, and need not.
        @Suppress("DEPRECATION")
        val type = if (mobile) ConnectivityManager.TYPE_MOBILE else ConnectivityManager.TYPE_WIFI
        val out = mutableListOf<DataSample>()
        // Documented to be null when permissions are missing or Android could not collect its count.
        val answer: NetworkStats = stats.querySummary(type, null, from, to) ?: return null
        answer.use { summary ->
            val b = NetworkStats.Bucket()
            while (summary.hasNextBucket()) {
                summary.getNextBucket(b)
                out += DataSample(b.uid, mobile, b.state == NetworkStats.Bucket.STATE_FOREGROUND, b.rxBytes, b.txBytes)
            }
        }
        return out
    }

    fun rows(apps: List<AppData>): List<DataRow> = apps.map(::row)

    private fun row(data: AppData): DataRow {
        fun plain(text: Int) = DataRow(data, ctx.getString(text), null)
        when (data.uid) {
            DataUse.SYSTEM -> return plain(R.string.data_system)
            DataUse.REMOVED -> return plain(R.string.data_removed)
            DataUse.HOTSPOT -> return plain(R.string.data_hotspot)
        }
        val pm = ctx.packageManager
        // Usually one; a few makers' apps share a number, and Android counts them together.
        val packages = pm.getPackagesForUid(data.uid)?.sorted().orEmpty()
        val first = packages.firstOrNull() ?: return plain(R.string.data_unknown)
        return try {
            val info = pm.getApplicationInfo(first, 0)
            val label = info.loadLabel(pm).toString()
            DataRow(
                data,
                if (packages.size == 1) label else ctx.getString(R.string.data_shared, label, packages.size - 1),
                first,
                info.loadIcon(pm),
            )
        } catch (_: PackageManager.NameNotFoundException) {
            plain(R.string.data_unknown)
        }
    }
}
