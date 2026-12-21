package io.github.dipro20debnath.nirapotta.core.data

import android.content.Context
import androidx.datastore.core.DataStore
import androidx.datastore.preferences.core.Preferences
import androidx.datastore.preferences.core.booleanPreferencesKey
import androidx.datastore.preferences.core.edit
import androidx.datastore.preferences.core.longPreferencesKey
import androidx.datastore.preferences.core.stringPreferencesKey
import androidx.datastore.preferences.core.stringSetPreferencesKey
import androidx.datastore.preferences.preferencesDataStore
import io.github.dipro20debnath.nirapotta.core.model.AppLanguage
import io.github.dipro20debnath.nirapotta.core.model.Consent
import io.github.dipro20debnath.nirapotta.core.model.PRIVACY_POLICY_VERSION
import io.github.dipro20debnath.nirapotta.core.model.SensorHistory
import io.github.dipro20debnath.nirapotta.core.model.SensorUse
import io.github.dipro20debnath.nirapotta.core.model.UserSettings
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.map

private val Context.settingsDataStore by preferencesDataStore(name = "settings")

/**
 * User settings and consent, kept in app-private storage (excluded from backup by
 * data_extraction_rules.xml). Nothing here ever leaves the device.
 */
class SettingsRepository(private val store: DataStore<Preferences>) {

    constructor(context: Context) : this(context.applicationContext.settingsDataStore)

    val settings: Flow<UserSettings> = store.data.map { p ->
        val consentVersion = p[Keys.consentVersion]
        UserSettings(
            language = AppLanguage.fromTag(p[Keys.language]),
            simpleMode = p[Keys.simpleMode] ?: false,
            onboardingDone = p[Keys.onboardingDone] ?: false,
            consent = consentVersion?.let { Consent(p[Keys.consentGranted] ?: false, it, p[Keys.consentAt] ?: 0L) },
            sensorWatch = p[Keys.sensorWatch] ?: false,
        )
    }

    suspend fun setLanguage(language: AppLanguage) {
        store.edit { it[Keys.language] = language.tag }
    }

    suspend fun setSimpleMode(enabled: Boolean) {
        store.edit { it[Keys.simpleMode] = enabled }
    }

    /** Records the consent decision for the current policy and marks onboarding as finished. */
    suspend fun recordConsent(granted: Boolean, atEpochMillis: Long = System.currentTimeMillis()) {
        store.edit {
            it[Keys.consentGranted] = granted
            it[Keys.consentVersion] = PRIVACY_POLICY_VERSION
            it[Keys.consentAt] = atEpochMillis
            it[Keys.onboardingDone] = true
            if (!granted) {
                it[Keys.sensorWatch] = false
                it.remove(Keys.sensorHistory)
            }
        }
    }

    suspend fun setSensorWatch(enabled: Boolean) {
        store.edit { it[Keys.sensorWatch] = enabled }
    }

    /** Camera and microphone uses of the last days, newest first (decision 044). */
    val sensorHistory: Flow<List<SensorUse>> = store.data.map { SensorHistory.decode(lines(it)) }.distinctUntilChanged()

    suspend fun addSensorUses(uses: List<SensorUse>, nowMillis: Long = System.currentTimeMillis()) {
        store.edit { it[Keys.sensorHistory] = SensorHistory.add(lines(it), uses, nowMillis).joinToString("\n") }
    }

    /** Uses older than [SensorHistory.KEEP_DAYS] go even when nothing new happens. */
    suspend fun trimSensorHistory(nowMillis: Long = System.currentTimeMillis()) {
        store.edit { p ->
            val before = lines(p)
            val after = SensorHistory.keep(before, nowMillis)
            if (after.size != before.size) p[Keys.sensorHistory] = after.joinToString("\n")
        }
    }

    suspend fun clearSensorHistory() {
        store.edit { it.remove(Keys.sensorHistory) }
    }

    private fun lines(p: Preferences): List<String> = p[Keys.sensorHistory]?.takeIf { it.isNotEmpty() }?.split("\n").orEmpty()

    /** When the background new-app check last ran; null before its first run. */
    suspend fun lastAppCheck(): Long? = store.data.first()[Keys.lastAppCheck]

    suspend fun setLastAppCheck(millis: Long) {
        store.edit { it[Keys.lastAppCheck] = millis }
    }

    /** "package|rule=millis" for notifications shown in the last day (NotificationPolicy). */
    suspend fun recentNotifications(): Set<String> = store.data.first()[Keys.recentNotifications] ?: emptySet()

    suspend fun setRecentNotifications(lines: Set<String>) {
        store.edit { it[Keys.recentNotifications] = lines }
    }

    private object Keys {
        val sensorWatch = booleanPreferencesKey("sensor_watch")
        val sensorHistory = stringPreferencesKey("sensor_history")
        val recentNotifications = stringSetPreferencesKey("recent_notifications")
        val lastAppCheck = longPreferencesKey("last_app_check")
        val language = stringPreferencesKey("language")
        val simpleMode = booleanPreferencesKey("simple_mode")
        val onboardingDone = booleanPreferencesKey("onboarding_done")
        val consentGranted = booleanPreferencesKey("consent_granted")
        val consentVersion = stringPreferencesKey("consent_policy_version")
        val consentAt = longPreferencesKey("consent_at")
    }
}
