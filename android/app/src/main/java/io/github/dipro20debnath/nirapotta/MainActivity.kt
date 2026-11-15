package io.github.dipro20debnath.nirapotta

import android.os.Bundle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.appcompat.app.AppCompatActivity
import androidx.appcompat.app.AppCompatDelegate
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.core.os.LocaleListCompat
import io.github.dipro20debnath.nirapotta.core.data.SettingsRepository
import io.github.dipro20debnath.nirapotta.core.designsystem.NirapottaTheme
import io.github.dipro20debnath.nirapotta.core.model.AppLanguage
import io.github.dipro20debnath.nirapotta.ui.HomeScreen
import io.github.dipro20debnath.nirapotta.ui.OnboardingScreen
import kotlinx.coroutines.launch

// AppCompatActivity (not ComponentActivity) so per-app language works on Android 10-12.
class MainActivity : AppCompatActivity() {
    private val settingsRepository by lazy { SettingsRepository(this) }

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
        setContent {
            val settings by settingsRepository.settings.collectAsState(initial = null)
            val scope = rememberCoroutineScope()
            var reviewingConsent by rememberSaveable { mutableStateOf(false) }
            val current = settings

            NirapottaTheme(simpleMode = current?.simpleMode ?: false) {
                when {
                    // Until settings load, show the plain background instead of flashing a screen.
                    current == null -> Box(Modifier.fillMaxSize().background(MaterialTheme.colorScheme.background))

                    current.needsOnboarding || reviewingConsent -> OnboardingScreen(
                        language = displayedLanguage(),
                        simpleMode = current.simpleMode,
                        onLanguageChange = { lang ->
                            scope.launch { settingsRepository.setLanguage(lang) }
                            // Recreates the activity in the new language; the step survives via rememberSaveable.
                            AppCompatDelegate.setApplicationLocales(LocaleListCompat.forLanguageTags(lang.tag))
                        },
                        onSimpleModeChange = { enabled -> scope.launch { settingsRepository.setSimpleMode(enabled) } },
                        onConsent = { granted ->
                            scope.launch { settingsRepository.recordConsent(granted) }
                            reviewingConsent = false
                        },
                        startAtConsent = reviewingConsent,
                    )

                    else -> HomeScreen(mayScan = current.mayScan, onReviewConsent = { reviewingConsent = true })
                }
            }
        }
    }

    /** The language the screen is actually shown in: the per-app choice if any, else the phone's language. */
    private fun displayedLanguage(): AppLanguage {
        val tag = AppCompatDelegate.getApplicationLocales()[0]?.language ?: resources.configuration.locales[0].language
        return if (tag == AppLanguage.Bangla.tag) AppLanguage.Bangla else AppLanguage.English
    }
}
