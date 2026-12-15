package io.github.dipro20debnath.nirapotta.core.rules

import io.github.dipro20debnath.nirapotta.core.model.InstalledApp

/**
 * What changed between two scans, for the live score (decision 041): while Nirapotta is open,
 * an app installed, updated or removed triggers a quiet rescan, and the home screen says why the
 * score moved ("Score fell: 87 → 34 · Newly installed: Bonus Taka").
 *
 * @property installed labels of apps that are new since the previous scan, sorted.
 * @property removed labels of apps that are gone, sorted.
 * @property newRisks findings that the previous scan did not have (same rule on the same app counts as old).
 */
data class ScoreChange(
    val from: Int,
    val to: Int,
    val installed: List<String>,
    val removed: List<String>,
    val newRisks: List<Finding>,
) {
    val fell: Boolean get() = to < from

    /** The app to open from the note: the most severe new risk's app, if any. */
    val worstNewApp: String? get() = newRisks.filter { it.app != null }.maxByOrNull { it.rule.level.rank }?.app?.packageName

    companion object {
        /** Null when nothing worth telling changed (same score, same apps, no new risk). */
        fun between(before: Assessment, beforeApps: List<InstalledApp>, after: Assessment, afterApps: List<InstalledApp>): ScoreChange? {
            val old = beforeApps.associateBy { it.packageName }
            val new = afterApps.associateBy { it.packageName }
            val installed = (new.keys - old.keys).map { new.getValue(it).label }.sortedBy { it.lowercase() }
            val removed = (old.keys - new.keys).map { old.getValue(it).label }.sortedBy { it.lowercase() }
            val known = before.findings.map(::key).toSet()
            val newRisks = after.findings.filter { key(it) !in known }
            if (before.score == after.score && installed.isEmpty() && removed.isEmpty() && newRisks.isEmpty()) return null
            return ScoreChange(before.score, after.score, installed, removed, newRisks)
        }

        private fun key(f: Finding): String = f.rule.id + "|" + (f.app?.packageName ?: "")
    }
}
