package io.github.dipro20debnath.nirapotta.core.rules

/**
 * Who gets a notification, on which channel, and how often (docs/ALERT_COPY.md, priority
 * matrix). Same matrix as Windows (Nirapotta.Core.Notifications): critical and high notify,
 * medium and low stay in the app, phone-wide settings never notify.
 */
object NotificationPolicy {
    const val CHANNEL_CRITICAL = "risk_critical"
    const val CHANNEL_HIGH = "risk_high"

    /** Channel id from an earlier build, removed on start-up. */
    const val LEGACY_CHANNEL = "new_app_risk"

    /** Same app and rule: at most one notification in this time. */
    const val SAME_SUBJECT_QUIET_MILLIS = 24L * 60 * 60 * 1000

    /** Per check (every 15 minutes) at most this many; the rest become one summary. */
    const val MAX_PER_RUN = 3

    fun channelFor(severity: Severity): String? = when (severity) {
        Severity.Critical -> CHANNEL_CRITICAL
        Severity.High -> CHANNEL_HIGH
        else -> null
    }

    /**
     * Stalkerware: whoever installed it may read this phone's notifications (many such apps
     * do), so the notification never names the app or says what was found.
     */
    fun isDiscreet(finding: Finding): Boolean = finding.rule.match.ioc != null

    fun key(finding: Finding): String = "${finding.app?.packageName}|${finding.rule.id}"

    data class Plan(val show: List<Finding>, val held: Int, val recent: Map<String, Long>)

    /**
     * @param recent keys notified recently with the time; entries older than a day are dropped.
     * One notification per app (its most severe finding), most severe apps first.
     */
    fun plan(findings: List<Finding>, recent: Map<String, Long>, now: Long): Plan {
        val kept = recent.filterValues { now - it < SAME_SUBJECT_QUIET_MILLIS }.toMutableMap()
        val perApp = findings
            .filter { it.worthNotifying }
            .groupBy { it.app!!.packageName }
            .values
            .map { list -> list.maxBy { it.rule.level.rank } }
            .filter { key(it) !in kept }
            .sortedByDescending { it.rule.level.rank }
        val show = perApp.take(MAX_PER_RUN)
        show.forEach { kept[key(it)] = now }
        return Plan(show, perApp.size - show.size, kept)
    }

    /** "key=millis" lines for DataStore. Keys contain no '=' (package names and rule ids). */
    fun encode(recent: Map<String, Long>): Set<String> = recent.map { (k, v) -> "$k=$v" }.toSet()

    fun decode(lines: Set<String>): Map<String, Long> = lines.mapNotNull { line ->
        val i = line.lastIndexOf('=')
        val t = line.substring(i + 1).toLongOrNull()
        if (i <= 0 || t == null) null else line.substring(0, i) to t
    }.toMap()
}
