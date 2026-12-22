package io.github.dipro20debnath.nirapotta.core.rules

import io.github.dipro20debnath.nirapotta.core.model.Capability
import io.github.dipro20debnath.nirapotta.core.model.CapabilityGrant
import io.github.dipro20debnath.nirapotta.core.model.InstalledApp
import io.github.dipro20debnath.nirapotta.core.model.IocEntry
import io.github.dipro20debnath.nirapotta.core.model.IocMatch
import io.github.dipro20debnath.nirapotta.core.model.MfsMatch
import io.github.dipro20debnath.nirapotta.core.model.MfsMatchKind
import io.github.dipro20debnath.nirapotta.core.model.MfsReference
import io.github.dipro20debnath.nirapotta.core.model.ScoreBand
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class RiskEngineTest {
    private val rules = RuleSet.parse(File(System.getProperty("rules.android")).readText())
    private val engine = RiskEngine(rules)

    private fun app(
        pkg: String,
        installer: String? = "com.android.vending",
        system: Boolean = false,
        vararg caps: Pair<Capability, Boolean>,
    ) = InstalledApp(
        packageName = pkg, label = pkg, versionName = null, versionCode = 1, isSystem = system,
        installer = installer, initiator = null, firstInstallMillis = 0, lastUpdateMillis = 0, signerSha256 = emptyList(),
        capabilities = caps.map { CapabilityGrant(it.first, it.second) }.toSet(),
    )

    private val sideloader = "com.google.android.packageinstaller"

    @Test
    fun realRuleFileLoads() {
        assertEquals("android", rules.platform)
        assertTrue(rules.rules.size >= 15)
    }

    @Test
    fun cleanPhoneScores100() {
        val a = engine.assess(listOf(app("com.whatsapp"), app("com.android.settings", installer = null, system = true)), emptyMap())
        assertEquals(100, a.score)
        assertEquals(ScoreBand.Excellent, a.band)
        assertTrue(a.findings.isEmpty())
    }

    @Test
    fun sikkahBotPatternIsCritical() {
        // A sideloaded "scholarship" app holding Accessibility: the exact SikkahBot setup.
        val a = engine.assess(listOf(app("bd.edu.scholarship", sideloader, false, Capability.Accessibility to true)), emptyMap())
        assertEquals("AND-004", a.findings.single().rule.id)
        assertEquals(ScoreBand.Critical, a.band)
        assertTrue(a.score <= rules.scoring.capWhenCritical)
    }

    /** Decision 048: the tick is a statement, so it is never shown over a problem. */
    @Test
    fun theTickIsOnlyForAPhoneThatIsReallyFine() {
        val fine = engine.assess(listOf(app("com.whatsapp")), emptyMap())
        assertTrue(fine.reassuring)
        assertFalse(engine.assess(listOf(app("x.sms", sideloader, false, Capability.Sms to true)), emptyMap()).reassuring)
        assertFalse(engine.assess(listOf(app("bd.edu.scholarship", sideloader, false, Capability.Accessibility to true)), emptyMap()).reassuring)
        assertFalse(Assessment(74, emptyList()).reassuring)
        // A high finding never gets the tick, whatever the score.
        val high = engine.assess(listOf(app("x.sms", sideloader, false, Capability.Sms to true)), emptyMap()).findings
        assertFalse(Assessment(95, high).reassuring)
    }

    @Test
    fun oneAppGivesOneFindingTheMostSevere() {
        // Sideloaded (low) + SMS granted (high) + Accessibility (critical) → only AND-004 is reported.
        val a = engine.assess(
            listOf(app("x.y", sideloader, false, Capability.Accessibility to true, Capability.Sms to true)),
            emptyMap(),
        )
        assertEquals(listOf("AND-004"), a.findings.map { it.rule.id })
    }

    @Test
    fun stalkerwareCertificateIsCriticalPackageOnlyIsHigh() {
        val entry = IocEntry("TheTruthSpy", "stalkerware", setOf("com.systemservice"), emptySet())
        val spy = app("com.systemservice")
        assertEquals("AND-001", engine.assess(listOf(spy), mapOf(spy.packageName to IocMatch(entry, true))).findings.single().rule.id)
        assertEquals("AND-002", engine.assess(listOf(spy), mapOf(spy.packageName to IocMatch(entry, false))).findings.single().rule.id)
    }

    @Test
    fun playStorePasswordManagerWithAccessibilityIsOnlyLow() {
        val a = engine.assess(listOf(app("com.bitwarden", caps = arrayOf(Capability.Accessibility to true))), emptyMap())
        assertEquals("AND-011", a.findings.single().rule.id)
        assertEquals(97, a.score) // 100 - low(3)
    }

    @Test
    fun everydayPlayAppsWithSmsKeepTheScoreExcellent() {
        // Seen on a real phone: WhatsApp, Truecaller and a smartwatch app all hold SMS.
        // Play reviews SMS access, so each is low; three of them cost 9 points, not 24.
        val apps = listOf("com.whatsapp", "com.truecaller", "com.transsion.oraimohealth").map { app(it, caps = arrayOf(Capability.Sms to true)) }
        val a = engine.assess(apps, emptyMap())
        assertEquals(listOf("AND-015", "AND-015", "AND-015"), a.findings.map { it.rule.id })
        assertEquals(91, a.score)
        assertEquals(ScoreBand.Excellent, a.band)
    }

    @Test
    fun smsFromAnotherStoreIsStillMedium() {
        val a = engine.assess(listOf(app("com.example.sms", installer = "com.sec.android.app.samsungapps", caps = arrayOf(Capability.Sms to true))), emptyMap())
        assertEquals("AND-026", a.findings.single().rule.id)
        assertEquals(92, a.score)
    }

    @Test
    fun repeatedFindingsAreCappedPerRule() {
        // Ten sideloaded apps count as three for scoring: 100 - 3 x low(3) = 91.
        val apps = (1..10).map { app("side.app$it", sideloader) }
        val a = engine.assess(apps, emptyMap())
        assertEquals(10, a.findings.size)
        assertEquals(91, a.score)
    }

    @Test
    fun highFindingCapsAtHighRisk() {
        val a = engine.assess(listOf(app("x.sms", sideloader, false, Capability.Sms to true)), emptyMap())
        assertEquals(ScoreBand.HighRisk, a.band)
        assertEquals(rules.scoring.capWhenHigh, a.score)
    }

    @Test
    fun fakeBkashFromOutsidePlayIsCritical() {
        val ref = MfsReference("bKash", listOf("bkash"), "com.bKash.customerapp", emptySet())
        val fake = app("com.bkash.update", sideloader)
        val a = engine.assess(listOf(fake), emptyMap(), mapOf(fake.packageName to MfsMatch(ref, MfsMatchKind.Impersonation)))
        assertEquals("AND-016", a.findings.single().rule.id)
        assertEquals(ScoreBand.Critical, a.band)
    }

    @Test
    fun deviceFlagsBecomePhoneWideFindings() {
        val a = engine.assess(emptyList(), emptyMap(), emptyMap(), setOf("no-screen-lock", "usb-debugging"))
        assertEquals(setOf("AND-019", "AND-023"), a.findings.map { it.rule.id }.toSet())
        assertTrue(a.findings.all { it.app == null && !it.worthNotifying })
    }

    @Test
    fun deviceRulesNeverMatchAnApp() {
        val a = engine.assess(listOf(app("com.whatsapp")), emptyMap(), emptyMap(), emptySet())
        assertTrue(a.findings.isEmpty())
    }

    @Test
    fun systemAppsAreNotFlaggedByStoreRules() {
        val a = engine.assess(listOf(app("com.google.android.marvin.talkback", system = true, caps = arrayOf(Capability.Accessibility to true))), emptyMap())
        assertTrue(a.findings.isEmpty())
    }
}
