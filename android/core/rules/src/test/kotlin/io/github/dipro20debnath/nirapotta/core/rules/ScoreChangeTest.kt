package io.github.dipro20debnath.nirapotta.core.rules

import io.github.dipro20debnath.nirapotta.core.model.Capability
import io.github.dipro20debnath.nirapotta.core.model.CapabilityGrant
import io.github.dipro20debnath.nirapotta.core.model.InstalledApp
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class ScoreChangeTest {
    private val engine = RiskEngine(RuleSet.parse(File(System.getProperty("rules.android")).readText()))
    private val sideloader = "com.google.android.packageinstaller"

    private fun app(pkg: String, label: String = pkg, installer: String? = "com.android.vending", accessibility: Boolean = false) = InstalledApp(
        packageName = pkg, label = label, versionName = null, versionCode = 1, isSystem = false,
        installer = installer, initiator = null, firstInstallMillis = 0, lastUpdateMillis = 0, signerSha256 = emptyList(),
        capabilities = if (accessibility) setOf(CapabilityGrant(Capability.Accessibility, true)) else emptySet(),
    )

    private val clean = listOf(app("com.whatsapp", "WhatsApp"), app("com.bkash.customerapp", "bKash"))
    private val risky = app("bd.edu.scholarship", "Scholarship 2026", sideloader, accessibility = true)

    @Test
    fun aRiskyInstallLowersTheScoreAndNamesTheApp() {
        val before = engine.assess(clean, emptyMap())
        val after = engine.assess(clean + risky, emptyMap())

        val change = ScoreChange.between(before, clean, after, clean + risky)!!

        assertTrue(change.fell)
        assertEquals(100, change.from)
        assertTrue(change.to < 50)
        assertEquals(listOf("Scholarship 2026"), change.installed)
        assertTrue(change.removed.isEmpty())
        assertEquals("AND-004", change.newRisks.single().rule.id)
        assertEquals("bd.edu.scholarship", change.worstNewApp)
    }

    @Test
    fun uninstallingItRaisesTheScoreBack() {
        val before = engine.assess(clean + risky, emptyMap())
        val after = engine.assess(clean, emptyMap())

        val change = ScoreChange.between(before, clean + risky, after, clean)!!

        assertFalse(change.fell)
        assertEquals(100, change.to)
        assertEquals(listOf("Scholarship 2026"), change.removed)
        assertTrue(change.newRisks.isEmpty())
        assertNull(change.worstNewApp)
    }

    @Test
    fun aHarmlessInstallIsStillToldButAnUnchangedRescanIsNot() {
        val before = engine.assess(clean, emptyMap())
        val plus = clean + app("org.wikipedia", "Wikipedia")
        val change = ScoreChange.between(before, clean, engine.assess(plus, emptyMap()), plus)!!
        assertEquals(change.from, change.to)
        assertEquals(listOf("Wikipedia"), change.installed)

        assertNull(ScoreChange.between(before, clean, engine.assess(clean, emptyMap()), clean))
    }

    @Test
    fun anOldRiskIsNotNewAgain() {
        val before = engine.assess(clean + risky, emptyMap())
        val more = clean + risky + app("org.wikipedia", "Wikipedia")
        val change = ScoreChange.between(before, clean + risky, engine.assess(more, emptyMap()), more)!!
        assertTrue(change.newRisks.isEmpty())
    }
}
