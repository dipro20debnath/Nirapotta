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

    @Test
    fun homeSimpleMode() {
        val done = scanned()
        check("home-simple", simpleMode = true) { HomeScreen(scan = done, simpleMode = true) }
    }

    @Test
    fun linkCheckDanger() = check("link-danger") {
        LinkCheckScreen(initialText = "https://bkash-bonus.example/login ভাই, আপনার OTP টা বলুন, এখনই", onBack = {})
    }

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
