package io.github.dipro20debnath.nirapotta.background

import android.content.Context
import io.github.dipro20debnath.nirapotta.core.model.InstalledApp
import io.github.dipro20debnath.nirapotta.core.model.IocMatch
import io.github.dipro20debnath.nirapotta.core.model.MfsMatch
import io.github.dipro20debnath.nirapotta.core.rules.Assessment
import io.github.dipro20debnath.nirapotta.core.rules.RiskEngine
import io.github.dipro20debnath.nirapotta.core.rules.RuleSet
import io.github.dipro20debnath.nirapotta.core.scanner.IndicatorLoader
import io.github.dipro20debnath.nirapotta.core.scanner.MfsReferenceLoader

/** The full judgement of a set of apps: stalkerware list, MFS lookalikes, then the rules. Shared by the screen and the background check. */
class AppAnalyzer(context: Context) {
    private val app = context.applicationContext
    private val iocs by lazy { IndicatorLoader.load(app) }
    private val mfs by lazy { MfsReferenceLoader.load(app) }
    private val engine by lazy { RiskEngine(RuleSet.parse(app.assets.open("rules/android.json").bufferedReader().use { it.readText() })) }

    data class Result(val iocMatches: Map<String, IocMatch>, val mfsMatches: Map<String, MfsMatch>, val assessment: Assessment)

    /** Hidden monitoring from Echap's list (not disclosed parental control). */
    fun isStalkerware(app: InstalledApp): Boolean = iocs.match(app)?.isStalkerware == true

    /** @param deviceFlags phone-wide flags from DeviceChecks; empty for the background new-app check. */
    fun analyze(apps: List<InstalledApp>, deviceFlags: Set<String> = emptySet()): Result {
        val iocMatches = apps.mapNotNull { a -> iocs.match(a)?.let { a.packageName to it } }.toMap()
        val mfsMatches = apps.mapNotNull { a -> mfs.check(a)?.let { a.packageName to it } }.toMap()
        return Result(iocMatches, mfsMatches, engine.assess(apps, iocMatches, mfsMatches, deviceFlags))
    }
}
