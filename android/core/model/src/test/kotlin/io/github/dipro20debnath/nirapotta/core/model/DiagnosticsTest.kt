package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Test

class DiagnosticsTest {
    private val d = Diagnostics(
        appVersion = "0.1.0", versionCode = 12, androidRelease = "14", sdk = 34, securityPatch = "2026-10-05",
        device = "samsung SM-A155F", language = "bn", consentGiven = true,
        lastScore = 24, lastRuleIds = listOf("AND-016", "AND-003", "AND-016"), logEvents = 7, logIntact = true,
    )

    @Test
    fun containsVersionsScoreAndRuleIdsOnly() {
        assertEquals(
            """
            Nirapotta 0.1.0 (12)
            Android 14 (API 34), patch 2026-10-05
            Device: samsung SM-A155F
            Language: bn; consent: yes
            Last scan: score 24; rules AND-003,AND-016
            Log: 7 events, chain intact
            """.trimIndent(),
            d.text(),
        )
    }

    @Test
    fun beforeAnyScanAndWithABrokenLog() {
        val t = d.copy(lastScore = null, logIntact = false).text()
        assertFalse(t.contains("AND-"))
        assert(t.contains("Last scan: not run"))
        assert(t.contains("chain BROKEN"))
    }
}
