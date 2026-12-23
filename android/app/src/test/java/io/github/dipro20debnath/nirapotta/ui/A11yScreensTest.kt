package io.github.dipro20debnath.nirapotta.ui

import androidx.activity.ComponentActivity
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.SemanticsProperties
import androidx.compose.ui.test.SemanticsMatcher
import androidx.compose.ui.test.assert
import io.github.dipro20debnath.nirapotta.R
import androidx.compose.ui.graphics.asAndroidBitmap
import androidx.compose.ui.test.captureToImage
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.onNodeWithText
import io.github.dipro20debnath.nirapotta.core.rules.ScoreChange
import com.github.takahirom.roborazzi.captureRoboImage
import io.github.dipro20debnath.nirapotta.core.designsystem.NirapottaTheme
import io.github.dipro20debnath.nirapotta.core.model.AppLanguage
import io.github.dipro20debnath.nirapotta.core.model.ChainStatus
import io.github.dipro20debnath.nirapotta.core.model.AppData
import io.github.dipro20debnath.nirapotta.core.model.DataPeriod
import io.github.dipro20debnath.nirapotta.core.model.DataUse
import io.github.dipro20debnath.nirapotta.data.DataRow
import io.github.dipro20debnath.nirapotta.core.model.Guess
import io.github.dipro20debnath.nirapotta.core.model.GuessReason
import io.github.dipro20debnath.nirapotta.core.model.Sensor
import io.github.dipro20debnath.nirapotta.core.model.SensorUse
import io.github.dipro20debnath.nirapotta.sensors.SensorText
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performScrollTo
import io.github.dipro20debnath.nirapotta.core.rules.Assessment
import org.junit.Assert.assertFalse
import org.junit.Assert.assertSame
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import java.io.File

/**
 * Day 23: every main screen through the accessibility rules in [A11yRules] (touch targets,
 * labels, clipped text, contrast, headings) and a screenshot for review, in each subclass's
 * setting: Bengali and English, text at 200%, dark.
 *
 * The phone is 360 dp wide (common for low-cost phones) and tall enough to hold the whole
 * scrolling screen, so the screenshot shows everything at once. Screenshots go to
 * app/build/outputs/roborazzi; docs/A11Y_REPORT.md says what was found.
 */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
abstract class A11yScreensTest(private val variant: String, private val tallWindow: Boolean = true) {
    val compose = TestActivity.rule()

    @get:Rule val rules = TestActivity.around(compose)

    private fun check(name: String, simpleMode: Boolean = false, content: @Composable () -> Unit) {
        compose.setContent { NirapottaTheme(simpleMode = simpleMode) { content() } }
        compose.waitForIdle()
        val dir = System.getProperty("roborazzi.output.dir") ?: "build/outputs/roborazzi"
        compose.onRoot().captureRoboImage(File(dir, "$name-$variant.png").path)
        val problems = A11yScreens.problems(compose, tallWindow)
        problems.forEach { println("A11Y $name-$variant $it") }
        assertTrue("$name-$variant: ${problems.joinToString("; ")}", problems.isEmpty())
    }

    @Test
    fun onboardingWelcome() = check("onboarding-welcome") {
        OnboardingScreen(AppLanguage.Bangla, simpleMode = false, onLanguageChange = {}, onSimpleModeChange = {}, onConsent = {})
    }

    @Test
    fun onboardingConsent() = check("onboarding-consent") {
        OnboardingScreen(AppLanguage.Bangla, simpleMode = false, onLanguageChange = {}, onSimpleModeChange = {}, onConsent = {}, startAtConsent = true)
    }

    @Test
    fun homeNotScanned() = check("home-idle") { HomeScreen(log = ChainStatus(ok = true, count = 3, head = "0".repeat(64))) }

    @Test
    fun homeWithProblems() {
        val done = scanned()
        check("home-problems") { HomeScreen(scan = done, log = ChainStatus(ok = true, count = 12, head = "0".repeat(64))) }
    }

    /** Decision 048: a phone with nothing wrong, with the tick. */
    @Test
    fun homeAllWell() {
        val done = scanned().copy(assessment = Assessment(100, emptyList()))
        check("home-all-well") { HomeScreen(scan = done) }
    }

    @Test
    fun homeScanning() = check("home-scanning") { HomeScreen(scan = InventoryState.Scanning) }

    /** TalkBack hears the score when a scan ends: the status is a polite live region whose words change. */
    @Test
    fun homeAnnouncesTheScore() {
        val done = scanned()
        var state by mutableStateOf<InventoryState>(InventoryState.Scanning)
        compose.setContent { NirapottaTheme { HomeScreen(scan = state) } }
        val live = SemanticsMatcher.expectValue(SemanticsProperties.LiveRegion, LiveRegionMode.Polite)
        compose.onNode(live).assert(SemanticsMatcher.expectValue(SemanticsProperties.ContentDescription, listOf(compose.activity.getString(R.string.inv_scanning))))
        state = done
        val band = compose.activity.getString(R.string.band_critical)
        compose.onNode(live).assert(
            SemanticsMatcher.expectValue(SemanticsProperties.ContentDescription, listOf(compose.activity.getString(R.string.score_spoken, done.assessment.score, band))),
        )
    }

    /** Decision 051: the gauge remembers what it showed, and a finished scan is taken note of once. */
    @Test
    fun homeKeepsTheLastScore() {
        val first = scanned()
        val better = first.copy(assessment = Assessment(100, emptyList()))
        val shown = ShownScore()
        var state by mutableStateOf<InventoryState>(first)
        compose.setContent { NirapottaTheme { HomeScreen(scan = state, shown = shown) } }
        compose.waitForIdle()
        assertSame(first, shown.last)
        state = InventoryState.Scanning
        compose.waitForIdle()
        assertTrue(shown.asked)
        assertSame(first, shown.last) // the new score will start from here
        state = better
        compose.waitForIdle()
        assertSame(better, shown.last)
        assertFalse(shown.asked)
    }

    @Test
    fun homeSimpleMode() {
        val done = scanned()
        check("home-simple", simpleMode = true) { HomeScreen(scan = done, simpleMode = true) }
    }

    @Test
    fun linkCheckDanger() = check("link-danger") {
        LinkCheckScreen(initialText = "https://bkash-bonus.example/login ভাই, আপনার OTP টা বলুন, এখনই", onBack = {})
    }

    /** Decision 051: a lens, not a tick, because nothing known is not proof. */
    @Test
    fun linkCheckNothingKnown() = check("link-nothing-known") { LinkCheckScreen(initialText = "https://example.com/", onBack = {}) }

    @Test
    fun appList() {
        val done = scanned()
        check("app-list") { InventoryScreen(done, onScan = {}, onBack = {}) }
    }

    @Test
    fun appDetail() {
        val done = scanned()
        check("app-detail") { InventoryScreen(done, onScan = {}, onBack = {}, initialSelection = SIDELOADED) }
        // Decision 041: a risky sideloaded app offers Android's own uninstall.
        compose.onNodeWithText(compose.activity.getString(R.string.uninstall_button, "Screen Helper")).assertExists()
    }

    /** Decision 041: the note that says why the score moved by itself, and what to open. */
    @Test
    fun homeLiveChange() {
        val done = scanned()
        val change = ScoreChange(100, done.assessment.score, installed = listOf("Screen Helper"), removed = emptyList(), newRisks = done.assessment.findings.take(1))
        check("home-live-change") { HomeScreen(scan = done, change = change) }
    }

    /** Decision 041: the note after Android's uninstall confirmation closes. */
    @Test
    fun appUninstall() {
        val done = scanned()
        check("app-uninstalled") { InventoryScreen(done, onScan = {}, onBack = {}, removal = Removal("Screen Helper", removed = true)) }
    }

    /** Decision 044: the watch's card at home, and its screen with everything on it: in use now, history, the explainer. */
    @Test
    fun homeSensors() = check("home-sensors") { HomeScreen(sensors = watching(), onOpenSensors = {}, onOpenData = {}) }

    @Test
    fun sensorsOff() = check("sensors-off") { Sensors(SensorWatchState()) }

    @Test
    fun sensorsOn() = check("sensors-on") { Sensors(watching()) }

    /** What the explainer says is read in full, and the use that may be a guess is never without "probably". */
    @Test
    fun sensorsExplained() {
        check("sensors-explained") { Sensors(watching().copy(hasUsageAccess = false, mayNotify = false)) }
        val app = compose.activity
        compose.onNodeWithText(SensorText.who(app, Guess(app.packageName, GuessReason.OnScreen))).assertExists()
        compose.onNodeWithText(app.getString(R.string.myth_show)).performScrollTo().performClick()
        compose.onNodeWithText(app.getString(R.string.myth_do)).assertExists()
        val problems = A11yScreens.problems(compose, tallWindow)
        assertTrue("sensors-explained-$variant open: ${problems.joinToString("; ")}", problems.isEmpty())
    }

    /** Decision 045: internet data by app, with and without Usage Access. */
    @Test
    fun dataNoAccess() = check("data-no-access") { Data(DataState()) }

    @Test
    fun dataFailed() = check("data-failed") { Data(DataState(true, failed = true)) }

    @Test
    fun dataByApp() {
        val rows = listOf(
            DataRow(AppData(10_100, 412_000_000, 1_930_000_000, 38_000_000, 96_000_000), "YouTube", "com.example.video", compose.activity.applicationInfo.loadIcon(compose.activity.packageManager)),
            DataRow(AppData(10_101, 88_000_000, 140_000_000, 61_000_000, 72_000_000), "Messenger", "com.example.chat"),
            DataRow(AppData(DataUse.SYSTEM, 1_200_000, 9_000_000, 800_000, 10_200_000), compose.activity.getString(R.string.data_system), null),
        )
        check("data-by-app") { Data(DataState(true, DataPeriod.Week, rows, mapOf(10_101 to 1_900_000L))) }
    }

    @Composable
    private fun Data(state: DataState) = DataScreen(state, {}, {}, {}, {}, {})

    @Composable
    private fun Sensors(state: SensorWatchState) = SensorScreen(state, {}, {}, {}, {}, {}, {})

    private fun watching(): SensorWatchState {
        val start = 1_797_840_000_000L
        val guess = Guess(compose.activity.packageName, GuessReason.OnScreen)
        return SensorWatchState(
            on = true,
            now = listOf(SensorUse(Sensor.Camera, guess, start)),
            recent = listOf(
                SensorUse(Sensor.Microphone, Guess(null, GuessReason.Unknown), start - 9_000_000, start - 8_000_000),
                SensorUse(Sensor.Camera, Guess(null, GuessReason.NoAccess), start - 90_000_000, start - 89_990_000),
            ),
            hasUsageAccess = true,
        )
    }

    private fun scanned(): InventoryState.Done = SamplePhone.scan(compose.activity)

    private companion object {
        const val SIDELOADED = SamplePhone.SIDELOADED
    }
}

@Config(qualifiers = "b+bn-w360dp-h2400dp-xhdpi")
class BengaliA11yTest : A11yScreensTest("bn")

@Config(qualifiers = "b+bn-w360dp-h7000dp-hdpi", fontScale = 2.0f)
class BengaliLargeTextA11yTest : A11yScreensTest("bn-200")

@Config(qualifiers = "en-w360dp-h7000dp-hdpi", fontScale = 2.0f)
class EnglishLargeTextA11yTest : A11yScreensTest("en-200")

@Config(qualifiers = "b+bn-w360dp-h2400dp-night-xhdpi")
class BengaliDarkA11yTest : A11yScreensTest("bn-dark")

/** A small phone (360 x 640 dp) at 200%: what does not fit must scroll, and the scrolling part must stay usable. */
@Config(qualifiers = "b+bn-w360dp-h640dp-xhdpi", fontScale = 2.0f)
class BengaliSmallPhoneA11yTest : A11yScreensTest("bn-small-200", tallWindow = false)

/** Runs [A11yRules] on what the rule's activity shows now. */
object A11yScreens {
    fun problems(compose: androidx.compose.ui.test.junit4.AndroidComposeTestRule<*, ComponentActivity>, tallWindow: Boolean = true): List<A11yRules.Problem> {
        compose.waitForIdle()
        val merged = compose.onRoot().fetchSemanticsNode()
        val unmerged = compose.onRoot(useUnmergedTree = true).fetchSemanticsNode()
        val screen = compose.onRoot().captureToImage().asAndroidBitmap()
        val activity = compose.activity
        return A11yRules.check(merged, unmerged, androidx.compose.ui.unit.Density(activity), screen, activity.resources.configuration.fontScale, tallWindow)
    }
}
