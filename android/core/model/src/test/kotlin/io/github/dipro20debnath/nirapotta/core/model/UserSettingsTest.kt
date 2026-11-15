package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class UserSettingsTest {
    @Test
    fun freshInstallNeedsOnboardingAndCannotScan() {
        val s = UserSettings()
        assertTrue(s.needsOnboarding)
        assertFalse(s.mayScan)
    }

    @Test
    fun agreeingToCurrentPolicyAllowsScanning() {
        val s = UserSettings(onboardingDone = true, consent = Consent(true, PRIVACY_POLICY_VERSION, 0))
        assertFalse(s.needsOnboarding)
        assertTrue(s.mayScan)
    }

    @Test
    fun decliningFinishesOnboardingButBlocksScanning() {
        val s = UserSettings(onboardingDone = true, consent = Consent(false, PRIVACY_POLICY_VERSION, 0))
        assertFalse(s.needsOnboarding)
        assertFalse(s.mayScan)
    }

    @Test
    fun consentToAnOlderPolicyIsAskedAgain() {
        val s = UserSettings(onboardingDone = true, consent = Consent(true, "2000-01-01", 0))
        assertTrue(s.needsOnboarding)
        assertFalse(s.mayScan)
    }

    @Test
    fun unknownLanguageTagFallsBackToBangla() {
        assertEquals(AppLanguage.Bangla, AppLanguage.fromTag("fr"))
        assertEquals(AppLanguage.English, AppLanguage.fromTag("en"))
        assertEquals(AppLanguage.Bangla, AppLanguage.fromTag(null))
    }
}
