package io.github.dipro20debnath.nirapotta.core.rules

import io.github.dipro20debnath.nirapotta.core.model.InstalledApp
import io.github.dipro20debnath.nirapotta.core.model.IocMatch
import io.github.dipro20debnath.nirapotta.core.model.MfsMatch
import io.github.dipro20debnath.nirapotta.core.model.ScoreBand

/** @property app the app at fault, or null for a phone-wide finding such as "no screen lock". */
data class Finding(val rule: RuleSpec, val app: InstalledApp?) {
    /** Worth interrupting the user with a notification: high or critical, about an app, so alerts stay rare and trusted. */
    val worthNotifying: Boolean get() = app != null && rule.level.rank >= Severity.High.rank
}

data class Assessment(val score: Int, val findings: List<Finding>) {
    val band: ScoreBand get() = ScoreBand.of(score)

    /**
     * Decision 048: the "all is well" tick is a statement, so only when it is true: a score in
     * the two best bands and nothing of high or critical risk, in an app or on the phone.
     */
    val reassuring: Boolean
        get() = (band == ScoreBand.Good || band == ScoreBand.Excellent) && findings.none { it.rule.level.rank >= Severity.High.rank }
}

/**
 * Applies the rules to every app and scores the result. The same formula runs on
 * Windows (Nirapotta.Core.Rules.RiskEngine), documented in docs/DECISIONS.md:
 *
 *  - each app yields at most one finding, its most severe matching rule;
 *  - score = 100 - sum over rules of weight(severity) x min(findings, perRuleMaxCount);
 *  - any critical finding caps the score at capWhenCritical, any high at capWhenHigh;
 *  - the score never goes below 0.
 */
class RiskEngine(private val rules: RuleSet) {

    fun assess(
        apps: List<InstalledApp>,
        iocMatches: Map<String, IocMatch>,
        mfsMatches: Map<String, MfsMatch> = emptyMap(),
        deviceFlags: Set<String> = emptySet(),
    ): Assessment {
        val appFindings = apps.mapNotNull { app ->
            rules.rules
                .filter { matches(it.match, app, iocMatches[app.packageName], mfsMatches[app.packageName]) }
                .maxByOrNull { it.level.rank }
                ?.let { Finding(it, app) }
        }
        val deviceFindings = rules.rules.filter { it.match.device != null && it.match.device in deviceFlags }.map { Finding(it, null) }
        val findings = (appFindings + deviceFindings)
            .sortedWith(compareByDescending<Finding> { it.rule.level.rank }.thenBy { it.app?.label?.lowercase() ?: "" })
        return Assessment(score(findings), findings)
    }

    fun score(findings: List<Finding>): Int {
        val s = rules.scoring
        var score = 100 - findings.groupBy { it.rule.id }.values.sumOf { group ->
            s.weight(group.first().rule.level) * minOf(group.size, s.perRuleMaxCount)
        }
        if (findings.any { it.rule.level == Severity.Critical }) score = minOf(score, s.capWhenCritical)
        else if (findings.any { it.rule.level == Severity.High }) score = minOf(score, s.capWhenHigh)
        return score.coerceIn(0, 100)
    }

    companion object {
        fun matches(m: AndroidMatch, app: InstalledApp, ioc: IocMatch?, mfs: MfsMatch? = null): Boolean {
            if (m.device != null) return false
            if (m.mfs != null && (mfs == null || mfs.kind.name.lowercase() != m.mfs)) return false
            if (m.ioc != null) {
                if (ioc == null || ioc.entry.type != m.ioc) return false
                if (m.iocBy == "certificate" && !ioc.byCertificate) return false
                if (m.iocBy == "package" && ioc.byCertificate) return false
            }
            if (m.source.isNotEmpty() && app.source.name !in m.source) return false
            val granted = app.capabilities.filter { it.granted }.map { it.capability.name }.toSet()
            if (!granted.containsAll(m.granted)) return false
            val requested = app.capabilities.map { it.capability.name }.toSet()
            if (!requested.containsAll(m.requested)) return false
            if (m.system != null && app.isSystem != m.system) return false
            return true
        }
    }
}
