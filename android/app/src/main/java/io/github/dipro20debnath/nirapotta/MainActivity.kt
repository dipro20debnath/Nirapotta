package io.github.dipro20debnath.nirapotta

import io.github.dipro20debnath.nirapotta.core.designsystem.reveal
import androidx.compose.runtime.Composable
import io.github.dipro20debnath.nirapotta.ui.InventoryState
import io.github.dipro20debnath.nirapotta.core.model.UserSettings
import io.github.dipro20debnath.nirapotta.core.model.ChainStatus
import io.github.dipro20debnath.nirapotta.core.model.Diagnostics
import android.os.Build
import android.content.ClipboardManager
import android.content.ClipData
import kotlinx.coroutines.withContext
import kotlinx.coroutines.Dispatchers
import android.widget.Toast
import androidx.activity.result.contract.ActivityResultContracts
import androidx.activity.compose.rememberLauncherForActivityResult
import android.os.Bundle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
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
import androidx.lifecycle.viewmodel.compose.viewModel
import android.content.Intent
import androidx.compose.runtime.LaunchedEffect
import io.github.dipro20debnath.nirapotta.background.NewAppWorker
import io.github.dipro20debnath.nirapotta.core.data.EventLog
import io.github.dipro20debnath.nirapotta.background.RiskNotifier
import io.github.dipro20debnath.nirapotta.core.data.SettingsRepository
import io.github.dipro20debnath.nirapotta.ui.NotificationPrompt
import io.github.dipro20debnath.nirapotta.core.designsystem.NirapottaTheme
import io.github.dipro20debnath.nirapotta.core.model.AppLanguage
import io.github.dipro20debnath.nirapotta.ui.DataRoute
import io.github.dipro20debnath.nirapotta.ui.HomeScreen
import io.github.dipro20debnath.nirapotta.ui.InventoryScreen
import io.github.dipro20debnath.nirapotta.ui.InventoryViewModel
import io.github.dipro20debnath.nirapotta.ui.LinkCheckScreen
import io.github.dipro20debnath.nirapotta.ui.OnboardingScreen
import io.github.dipro20debnath.nirapotta.ui.SensorRoute
import io.github.dipro20debnath.nirapotta.ui.rememberSensorWatch
import io.github.dipro20debnath.nirapotta.sensors.SensorNotifier
import kotlinx.coroutines.launch

// AppCompatActivity (not ComponentActivity) so per-app language works on Android 10-12.
class MainActivity : AppCompatActivity() {
    private val settingsRepository by lazy { SettingsRepository(this) }

    // The same instance that viewModel() gives the screens; here so that coming back to the app can refresh it.
    private val inventoryModel: InventoryViewModel by viewModels()

    override fun onResume() {
        super.onResume()
        // Live score: apps installed or removed while Nirapotta was in the background.
        inventoryModel.refreshIfAppsChanged()
    }

    /** Package to show when opened from a risk notification. */
    private var notificationFocus by mutableStateOf<String?>(null)

    /** Text shared to the app (a link or an SMS from Messages, WhatsApp...): opens the link check. */
    private var sharedText by mutableStateOf<String?>(null)

    /** Opened from the camera and microphone notification: show who used them. */
    private var sensorsAsked by mutableStateOf(false)

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        sensorsAsked = intent.getBooleanExtra(SensorNotifier.EXTRA_OPEN_SENSORS, false)
        notificationFocus = intent.getStringExtra(RiskNotifier.EXTRA_FOCUS_PACKAGE)
        sharedText = sharedTextOf(intent)
    }

    private fun sharedTextOf(intent: Intent?): String? =
        if (intent?.action == Intent.ACTION_SEND && intent.type == "text/plain") intent.getStringExtra(Intent.EXTRA_TEXT) else null

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
        if (savedInstanceState == null) {
            notificationFocus = intent.getStringExtra(RiskNotifier.EXTRA_FOCUS_PACKAGE)
            sharedText = sharedTextOf(intent)
            sensorsAsked = intent.getBooleanExtra(SensorNotifier.EXTRA_OPEN_SENSORS, false)
        }
        // Channels exist from the first start, so they can be tuned in system settings before any alert.
        RiskNotifier(this).ensureChannels()
        setContent {
            val settings by settingsRepository.settings.collectAsState(initial = null)
            val scope = rememberCoroutineScope()
            var reviewingConsent by rememberSaveable { mutableStateOf(false) }
            var showInventory by rememberSaveable { mutableStateOf(false) }
            var showLinkCheck by rememberSaveable { mutableStateOf(false) }
            var showSensors by rememberSaveable { mutableStateOf(false) }
            var showData by rememberSaveable { mutableStateOf(false) }
            var linkText by rememberSaveable { mutableStateOf<String?>(null) }
            var focusApp by rememberSaveable { mutableStateOf<String?>(null) }
            val inventory: InventoryViewModel = viewModel()
            val inventoryState by inventory.state.collectAsState()
            val logStatus by inventory.log.collectAsState()
            val scoreChange by inventory.change.collectAsState()
            val removal by inventory.removal.collectAsState()
            LaunchedEffect(Unit) { inventory.refreshLog() }
            val exportLog = rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/json")) { uri ->
                if (uri != null) {
                    scope.launch {
                        val ok = try {
                            val text = inventory.exportLog(appVersion())
                            withContext(Dispatchers.IO) {
                                contentResolver.openOutputStream(uri)?.use { it.write(text.toByteArray(Charsets.UTF_8)) } != null
                            }
                        } catch (_: java.io.IOException) {
                            false
                        }
                        Toast.makeText(this@MainActivity, if (ok) R.string.log_exported else R.string.log_export_failed, Toast.LENGTH_SHORT).show()
                    }
                }
            }
            val current = settings

            // The background new-app check runs only with consent.
            LaunchedEffect(current?.mayScan) {
                current?.mayScan?.let { inventory.mayScan = it }
                when (current?.mayScan) {
                    true -> NewAppWorker.schedule(applicationContext)
                    false -> NewAppWorker.cancel(applicationContext)
                    null -> Unit
                }
            }
            val sensors = rememberSensorWatch(current, settingsRepository)
            // The newest request wins over whichever screen was open.
            LaunchedEffect(sharedText) {
                sharedText?.let { linkText = it; showLinkCheck = true; sharedText = null }
            }
            LaunchedEffect(notificationFocus) {
                notificationFocus?.let { focusApp = it; showInventory = true; showSensors = false; showData = false; notificationFocus = null }
            }
            LaunchedEffect(sensorsAsked) {
                if (sensorsAsked) { showSensors = true; showData = false; showLinkCheck = false; linkText = null; sensorsAsked = false }
            }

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
                            scope.launch {
                                settingsRepository.recordConsent(granted)
                                EventLog(applicationContext).append(if (granted) "consent.granted" else "consent.withdrawn", "info", "policy ${io.github.dipro20debnath.nirapotta.core.model.PRIVACY_POLICY_VERSION}")
                            }
                            reviewingConsent = false
                        },
                        startAtConsent = reviewingConsent,
                    )

                    // Only what the user pastes or shares, checked on the phone: no consent to scan needed.
                    showLinkCheck -> Arriving {
                        LinkCheckScreen(
                            initialText = linkText,
                            onBack = { showLinkCheck = false; linkText = null },
                        )
                    }

                    showSensors && current.mayScan -> Arriving { SensorRoute(sensors, settingsRepository, onBack = { showSensors = false }) }

                    showData && current.mayScan -> Arriving { DataRoute(onBack = { showData = false }) }

                    // The scan reads the app list, so it is only reachable with consent.
                    showInventory && current.mayScan -> Arriving {
                        InventoryScreen(
                            state = inventoryState,
                            onScan = inventory::scan,
                            onBack = { showInventory = false; focusApp = null; inventory.dismissRemoval() },
                            initialSelection = focusApp,
                            removal = removal,
                            onUninstallReturned = inventory::uninstallReturned,
                            onDismissRemoval = inventory::dismissRemoval,
                        )
                    }

                    else -> HomeScreen(
                        mayScan = current.mayScan,
                        notificationPrompt = { NotificationPrompt(current.mayScan) },
                        scan = inventoryState,
                        shown = inventory.shown,
                        onReviewConsent = { reviewingConsent = true },
                        onScan = inventory::scan,
                        onOpenList = { focusApp = null; showInventory = true },
                        onOpenApp = { pkg -> focusApp = pkg; showInventory = true },
                        log = logStatus,
                        onExportLog = { exportLog.launch("nirapotta-log-${java.time.LocalDate.now()}.json") },
                        onCopyDiagnostics = { copyDiagnostics(current, inventoryState, logStatus) },
                        onCheckLink = { linkText = null; showLinkCheck = true },
                        simpleMode = current.simpleMode,
                        onSimpleModeChange = { enabled -> scope.launch { settingsRepository.setSimpleMode(enabled) } },
                        change = scoreChange,
                        onDismissChange = inventory::dismissChange,
                        sensors = sensors,
                        onOpenSensors = { showSensors = true },
                        onOpenData = { showData = true },
                    )
                }
            }
        }
    }

    /** Decision 051: a screen opened from home comes in from the side, once; home itself is simply there again. */
    @Composable
    private fun Arriving(screen: @Composable () -> Unit) =
        Box(Modifier.fillMaxSize().background(MaterialTheme.colorScheme.background)) { Box(Modifier.reveal(sideways = true)) { screen() } }

    /** Bug-report details for testers (docs/TESTERS.md); no app names, see Diagnostics. */
    private fun copyDiagnostics(settings: UserSettings, scan: InventoryState, log: ChainStatus?) {
        val info = packageManager.getPackageInfo(packageName, 0)
        val done = scan as? InventoryState.Done
        val text = Diagnostics(
            appVersion = info.versionName ?: "?",
            versionCode = info.longVersionCode,
            androidRelease = Build.VERSION.RELEASE,
            sdk = Build.VERSION.SDK_INT,
            securityPatch = Build.VERSION.SECURITY_PATCH,
            device = "${Build.MANUFACTURER} ${Build.MODEL}",
            language = displayedLanguage().tag,
            consentGiven = settings.mayScan,
            lastScore = done?.assessment?.score,
            lastRuleIds = done?.assessment?.findings?.map { it.rule.id } ?: emptyList(),
            logEvents = log?.count,
            logIntact = log?.ok,
        ).text()
        getSystemService(ClipboardManager::class.java)?.setPrimaryClip(ClipData.newPlainText("Nirapotta diagnostics", text))
        // Android 13+ shows its own "copied" confirmation.
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU) Toast.makeText(this, R.string.diag_copied, Toast.LENGTH_SHORT).show()
    }

    private fun appVersion(): String = packageManager.getPackageInfo(packageName, 0).versionName ?: "?"

    /** The language the screen is actually shown in: the per-app choice if any, else the phone's language. */
    private fun displayedLanguage(): AppLanguage {
        val tag = AppCompatDelegate.getApplicationLocales()[0]?.language ?: resources.configuration.locales[0].language
        return if (tag == AppLanguage.Bangla.tag) AppLanguage.Bangla else AppLanguage.English
    }
}
