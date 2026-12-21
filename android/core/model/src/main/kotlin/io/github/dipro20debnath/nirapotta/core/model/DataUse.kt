package io.github.dipro20debnath.nirapotta.core.model

import java.time.Instant
import java.time.ZoneId

/** How far back the internet data list looks (decision 045). Today is the calendar day on this phone. */
enum class DataPeriod(private val daysBefore: Long) {
    Today(0), Week(6), Month(29);

    fun startMillis(nowMillis: Long, zone: ZoneId): Long =
        Instant.ofEpochMilli(nowMillis).atZone(zone).toLocalDate().minusDays(daysBefore).atStartOfDay(zone).toInstant().toEpochMilli()
}

/** One line of Android's own count. [uid] is Android's number for an app. */
data class DataSample(val uid: Int, val mobile: Boolean, val onScreen: Boolean, val received: Long, val sent: Long)

/** One app's total in a period, in bytes. */
data class AppData(val uid: Int, val mobile: Long, val wifi: Long, val sent: Long, val background: Long) {
    val total: Long get() = mobile + wifi
}

object DataUse {
    /** Android's own parts (numbers below 10000, such as the download and DNS services) in one row. */
    const val SYSTEM = 1000

    /** Android's own numbers for apps that are gone, and for other devices on this phone's hotspot. */
    const val REMOVED = -4
    const val HOTSPOT = -5

    /** Less than this since the last look is background chatter, not news. */
    const val NEWS_BYTES = 50_000L

    private const val PER_USER = 100_000
    private const val FIRST_APP = 10_000

    /** Most data first; apps that used none are left out. */
    fun perApp(samples: List<DataSample>): List<AppData> = samples
        .groupBy { if (it.uid >= 0 && it.uid % PER_USER < FIRST_APP) SYSTEM else it.uid }
        .map { (uid, all) ->
            fun sum(which: (DataSample) -> Boolean) = all.filter(which).sumOf { it.received + it.sent }
            AppData(uid, mobile = sum { it.mobile }, wifi = sum { !it.mobile }, sent = all.sumOf { it.sent }, background = sum { !it.onScreen })
        }
        .filter { it.total > 0 }
        .sortedWith(compareByDescending<AppData> { it.total }.thenBy { it.uid })

    /** What each app used between two looks at the same period, where it is worth saying. */
    fun since(before: List<AppData>, now: List<AppData>): Map<Int, Long> {
        val old = before.associate { it.uid to it.total }
        return now.associate { it.uid to it.total - (old[it.uid] ?: 0) }.filterValues { it >= NEWS_BYTES }
    }
}
