package io.github.dipro20debnath.nirapotta.ui

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.drawable.AdaptiveIconDrawable
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.requiredSize
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asAndroidBitmap
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.test.captureToImage
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performScrollTo
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.foundation.Image
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.core.designsystem.NirapottaTheme
import io.github.dipro20debnath.nirapotta.core.model.AppLanguage
import io.github.dipro20debnath.nirapotta.core.model.ChainStatus
import org.junit.Assert.assertEquals
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import java.awt.image.BufferedImage
import java.io.File
import java.util.TimeZone
import javax.imageio.ImageIO

/**
 * Day 27: the Play store images, drawn from the app's real screens on [SamplePhone]: phone
 * screenshots at 1080 x 1920 (360 x 640 dp at 3x, a 9:16 phone), the 1024 x 500 feature
 * graphic, and the 512 x 512 icon from the launcher icon. Screenshots and the feature graphic
 * are 24-bit PNG without alpha, the icon 32-bit PNG.
 *
 * Every run renders them and checks their size. `./gradlew :app:testDebugUnitTest
 * --tests '*StoreAssets*' -PstoreAssets` also writes them to fastlane/metadata/android/<locale>/images,
 * where the store upload (and a person) picks them up.
 */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
abstract class StoreScreenshotsTest(private val locale: String, private val language: AppLanguage) {
    val compose = TestActivity.rule()

    @get:Rule val rules = TestActivity.around(compose)

    private fun shot(file: String, scrollTo: String? = null, content: @Composable () -> Unit) {
        val zone = TimeZone.getDefault()
        TimeZone.setDefault(TimeZone.getTimeZone("Asia/Dhaka"))  // install dates as a phone in Bangladesh shows them
        try {
            compose.setContent { NirapottaTheme { content() } }
            compose.waitForIdle()
            if (scrollTo != null) compose.onNodeWithText(scrollTo).performScrollTo()
            compose.waitForIdle()
            val image = compose.onRoot().captureToImage().asAndroidBitmap()
            assertEquals("$file width", 1080, image.width)
            assertEquals("$file height", 1920, image.height)
            StoreImages.write(image, "$locale/images/phoneScreenshots/$file", alpha = false)
        } finally {
            TimeZone.setDefault(zone)
        }
    }

    private fun text(id: Int) = compose.activity.getString(id)

    @Test
    fun home() {
        val done = SamplePhone.scan(compose.activity)
        shot("1_home.png") { HomeScreen(scan = done, log = ChainStatus(ok = true, count = 12, head = "0".repeat(64))) }
    }

    @Test
    fun fakeAppDetails() {
        val done = SamplePhone.scan(compose.activity)
        shot("2_fake_app.png") {
            InventoryScreen(done, onScan = {}, onBack = {}, initialSelection = SamplePhone.FAKE_MFS)
        }
    }

    @Test
    fun scamLink() = shot("3_link_check.png", scrollTo = text(R.string.link_verdict_danger)) {
        LinkCheckScreen(initialText = "https://bkash-bonus.example/login", onBack = {})
    }

    @Test
    fun appList() {
        val done = SamplePhone.scan(compose.activity)
        shot("4_apps.png") { InventoryScreen(done, onScan = {}, onBack = {}) }
    }

    @Test
    fun consent() = shot("5_consent.png", scrollTo = text(R.string.onb_we_dont_2)) {
        OnboardingScreen(language, simpleMode = false, onLanguageChange = {}, onSimpleModeChange = {}, onConsent = {}, startAtConsent = true)
    }
}

@Config(qualifiers = "b+bn-w360dp-h640dp-xxhdpi")
class BengaliStoreScreenshotsTest : StoreScreenshotsTest("bn-BD", AppLanguage.Bangla)

@Config(qualifiers = "en-w360dp-h640dp-xxhdpi")
class EnglishStoreScreenshotsTest : StoreScreenshotsTest("en-US", AppLanguage.English)

/** The feature graphic (1024 x 500) in each language, and the 512 x 512 icon. */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
abstract class StoreGraphicsTest(private val locale: String, private val name: String, private val line: String, private val small: String) {
    val compose = TestActivity.rule()

    @get:Rule val rules = TestActivity.around(compose)

    @Test
    fun featureGraphic() {
        compose.setContent { FeatureGraphic(name, line, small) }
        compose.waitForIdle()
        val image = compose.onRoot().captureToImage().asAndroidBitmap()
        assertEquals(1024, image.width)
        assertEquals(500, image.height)
        StoreImages.write(image, "$locale/images/featureGraphic.png", alpha = false)
    }

    /** What a launcher shows of the adaptive icon (its middle 72 of 108 dp), full square: Play rounds the corners itself. */
    @Test
    fun icon() {
        val icon = compose.activity.getDrawable(R.mipmap.ic_launcher) as AdaptiveIconDrawable
        val full = 512 * 108 / 72
        val layers = Bitmap.createBitmap(full, full, Bitmap.Config.ARGB_8888)
        val canvas = Canvas(layers)
        listOf(icon.background, icon.foreground).forEach { it.setBounds(0, 0, full, full); it.draw(canvas) }
        val inset = (full - 512) / 2
        val image = Bitmap.createBitmap(layers, inset, inset, 512, 512)
        assertEquals(512, image.width)
        StoreImages.write(image, "$locale/images/icon.png", alpha = true)
    }
}

@Config(qualifiers = "b+bn-w1024dp-h500dp-mdpi")
class BengaliStoreGraphicsTest : StoreGraphicsTest(
    "bn-BD", "নিরাপত্তা", "ভুয়া মোবাইল ব্যাংকিং অ্যাপ আর\nপ্রতারণার লিংক চিনুন", "সব যাচাই আপনার ফোনের ভেতরেই। কিছুই বাইরে পাঠানো হয় না।",
)

@Config(qualifiers = "en-w1024dp-h500dp-mdpi")
class EnglishStoreGraphicsTest : StoreGraphicsTest(
    "en-US", "Nirapotta", "Spot fake mobile-money apps\nand scam links", "Everything is checked on your phone. Nothing is sent anywhere.",
)

/** The launcher icon's shield on the brand teal, with the name and one line. No other brand's name or logo. */
@Composable
private fun FeatureGraphic(name: String, line: String, small: String) {
    Row(
        Modifier.fillMaxSize().background(Color(0xFF0F766E)).padding(horizontal = 64.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        // The launcher shield sits in the middle of a 108-unit square: lay the drawing out at
        // twice the box (drawn at that size, so the edges stay sharp) and let it overhang.
        Box(Modifier.size(240.dp), contentAlignment = Alignment.Center) {
            Image(painterResource(R.drawable.ic_launcher_foreground), contentDescription = null, modifier = Modifier.requiredSize(480.dp))
        }
        Spacer(Modifier.width(24.dp))
        Column(verticalArrangement = Arrangement.spacedBy(14.dp)) {
            Text(name, color = Color.White, fontSize = 64.sp, fontWeight = FontWeight.Bold, lineHeight = 76.sp)
            Text(line, color = Color.White, fontSize = 32.sp, lineHeight = 44.sp)
            Text(small, color = Color(0xFFCCFBF1), fontSize = 22.sp, lineHeight = 32.sp)
        }
    }
}

object StoreImages {
    /** Writes `image` under the store folder when the build asks for it (-PstoreAssets). */
    fun write(image: Bitmap, path: String, alpha: Boolean) {
        val root = System.getProperty("store.assets.dir") ?: return
        val pixels = IntArray(image.width * image.height)
        image.getPixels(pixels, 0, image.width, 0, 0, image.width, image.height)
        val out = BufferedImage(image.width, image.height, if (alpha) BufferedImage.TYPE_INT_ARGB else BufferedImage.TYPE_INT_RGB)
        out.setRGB(0, 0, image.width, image.height, pixels, 0, image.width)
        val file = File(root, path)
        file.parentFile.mkdirs()
        check(ImageIO.write(out, "png", file)) { "no PNG writer" }
        println("store image: $file")
    }
}
