package io.github.dipro20debnath.nirapotta.core.data

import androidx.datastore.preferences.core.PreferenceDataStoreFactory
import io.github.dipro20debnath.nirapotta.core.model.AppLanguage
import io.github.dipro20debnath.nirapotta.core.model.PRIVACY_POLICY_VERSION
import io.github.dipro20debnath.nirapotta.core.model.UserSettings
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.UnconfinedTestDispatcher
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder

class SettingsRepositoryTest {
    @get:Rule
    val tmp = TemporaryFolder()

    private fun TestScope.repository() = SettingsRepository(
        PreferenceDataStoreFactory.create(scope = backgroundScope) { tmp.newFile("settings.preferences_pb").also { it.delete() } },
    )

    @Test
    fun startsWithDefaults() = runTest(UnconfinedTestDispatcher()) {
        assertEquals(UserSettings(), repository().settings.first())
    }

    @Test
    fun savesLanguageAndSimpleMode() = runTest(UnconfinedTestDispatcher()) {
        val repo = repository()
        repo.setLanguage(AppLanguage.English)
        repo.setSimpleMode(true)
        val s = repo.settings.first()
        assertEquals(AppLanguage.English, s.language)
        assertTrue(s.simpleMode)
        assertTrue(s.needsOnboarding)
    }

    @Test
    fun recordingConsentFinishesOnboarding() = runTest(UnconfinedTestDispatcher()) {
        val repo = repository()
        repo.recordConsent(granted = true, atEpochMillis = 1_763_200_000_000)
        val s = repo.settings.first()
        assertFalse(s.needsOnboarding)
        assertTrue(s.mayScan)
        assertEquals(PRIVACY_POLICY_VERSION, s.consent?.policyVersion)
        assertEquals(1_763_200_000_000, s.consent?.atEpochMillis)
    }

    @Test
    fun decliningIsRememberedAndBlocksScanning() = runTest(UnconfinedTestDispatcher()) {
        val repo = repository()
        repo.recordConsent(granted = false)
        val s = repo.settings.first()
        assertFalse(s.needsOnboarding)
        assertFalse(s.mayScan)
    }

    @Test
    fun lastAppCheckStartsEmptyAndPersists() = runTest(UnconfinedTestDispatcher()) {
        val repo = repository()
        assertEquals(null, repo.lastAppCheck())
        repo.setLastAppCheck(42L)
        assertEquals(42L, repo.lastAppCheck())
    }
}
