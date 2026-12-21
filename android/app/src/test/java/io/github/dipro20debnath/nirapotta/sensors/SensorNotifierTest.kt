package io.github.dipro20debnath.nirapotta.sensors

import android.Manifest
import android.app.Notification
import android.app.NotificationManager
import android.content.pm.ApplicationInfo
import android.content.pm.PackageInfo
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.view.View
import android.widget.FrameLayout
import androidx.test.core.app.ApplicationProvider
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.core.model.Guess
import io.github.dipro20debnath.nirapotta.core.model.GuessReason
import io.github.dipro20debnath.nirapotta.core.model.Sensor
import io.github.dipro20debnath.nirapotta.core.model.SensorChanges
import io.github.dipro20debnath.nirapotta.core.model.SensorUse
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import java.io.File

/** Decision 044: what the pop-up says, when it pops up, and what it keeps to itself. */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(qualifiers = "b+bn-w360dp-h640dp-xhdpi")
class SensorNotifierTest {
    private val app = ApplicationProvider.getApplicationContext<android.app.Application>()
    private val manager = app.getSystemService(NotificationManager::class.java)
    private val notifier = SensorNotifier(app)
    private val own = Guess(app.packageName, GuessReason.OnScreen)
    private val start = 1_797_840_000_000L
    private val camera = SensorUse(Sensor.Camera, own, start)
    private val microphone = SensorUse(Sensor.Microphone, own, start)

    @Before
    fun allow() = shadowOf(app).grantPermissions(Manifest.permission.POST_NOTIFICATIONS)

    private fun posted(): Notification? = shadowOf(manager).getNotification(SensorNotifier.USE_ID)
    private fun Notification.title() = extras.getCharSequence(Notification.EXTRA_TITLE).toString()
    private fun Notification.text() = extras.getCharSequence(Notification.EXTRA_TEXT).toString()

    /** Android's sign for "do not pop up or make a sound again". */
    private fun Notification.quiet() = group == "silent"

    /** The view as the phone would lay it out, for a look at build/outputs/roborazzi. */
    private fun draw(n: Notification, name: String) {
        val view = n.headsUpContentView.apply(app, FrameLayout(app))
        val density = app.resources.displayMetrics.density
        view.measure(View.MeasureSpec.makeMeasureSpec((300 * density).toInt(), View.MeasureSpec.EXACTLY), View.MeasureSpec.UNSPECIFIED)
        view.layout(0, 0, view.measuredWidth, view.measuredHeight)
        val picture = Bitmap.createBitmap(view.width, view.height, Bitmap.Config.ARGB_8888)
        view.draw(Canvas(picture).apply { drawColor(Color.WHITE) })
        val dir = File(System.getProperty("roborazzi.output.dir") ?: "build/outputs/roborazzi").apply { mkdirs() }
        File(dir, "$name.png").outputStream().use { picture.compress(Bitmap.CompressFormat.PNG, 100, it) }
        assertTrue("$name is too tall for a pop-up", view.height / density <= 88)
    }

    @Test
    fun startsLoudEndsQuiet() {
        notifier.show(SensorChanges(listOf(camera, microphone), emptyList()), listOf(camera, microphone))
        val on = posted()!!
        assertEquals("ক্যামেরা ও মাইক চালু হয়েছে", on.title())
        assertTrue(on.text(), on.text().startsWith("সম্ভবত "))
        assertFalse(on.quiet())
        draw(on, "sensor-popup-both")

        // The microphone goes off, the camera stays on.
        notifier.show(SensorChanges(emptyList(), listOf(microphone.copy(endMillis = start + 60_000))), listOf(camera))
        assertEquals("ক্যামেরা চালু হয়েছে", posted()!!.title())
        assertTrue(posted()!!.quiet())

        notifier.show(SensorChanges(emptyList(), listOf(camera.copy(endMillis = start + 3 * 60_000))), emptyList())
        val off = posted()!!
        assertEquals("ক্যামেরা বন্ধ হয়েছে", off.title())
        assertTrue(off.text(), "৩ মিনিট" in off.text() || "3 মিনিট" in off.text())
        assertTrue(off.quiet())
        assertTrue(off.timeoutAfter > 0)
        draw(off, "sensor-popup-off")
    }

    @Test
    fun aUseTooShortToShowPopsUpOnce() {
        val done = camera.copy(endMillis = start + 300)
        notifier.show(SensorChanges(emptyList(), listOf(done), unseen = listOf(done)), emptyList())
        assertFalse(posted()!!.quiet())
    }

    /** A watching app may read notifications: on the stalkerware list, it is not named here (as in RiskNotifier). */
    @Test
    fun stalkerwareIsNotNamed() {
        val watcher = "com.apspy.app"
        shadowOf(app.packageManager).installPackage(
            PackageInfo().apply {
                packageName = watcher
                applicationInfo = ApplicationInfo().apply { packageName = watcher; name = "Watcher" }
            },
        )
        val use = camera.copy(guess = Guess(watcher, GuessReason.InBackground))
        notifier.show(SensorChanges(listOf(use), emptyList()), listOf(use))
        val text = posted()!!.text()
        assertTrue(text, text.startsWith(app.getString(R.string.notif_discreet_text)))
        assertFalse(text, watcher in text || "Watcher" in text)
    }

    /** The lock screen says what, never who. */
    @Test
    fun lockScreen() {
        notifier.show(SensorChanges(listOf(camera), emptyList()), listOf(camera))
        val n = posted()!!
        assertEquals(Notification.VISIBILITY_PRIVATE, n.visibility)
        assertEquals("ক্যামেরা চালু হয়েছে", n.publicVersion.title())
        assertNull(n.publicVersion.extras.getCharSequence(Notification.EXTRA_TEXT))
    }

    @Test
    fun makesNoSoundButMayPopUp() {
        notifier.show(SensorChanges(listOf(camera), emptyList()), listOf(camera))
        val use = manager.getNotificationChannel(SensorNotifier.CHANNEL_USE)
        assertEquals(NotificationManager.IMPORTANCE_HIGH, use.importance)
        assertNull(use.sound)
        assertFalse(use.shouldVibrate())
        assertEquals(NotificationManager.IMPORTANCE_LOW, manager.getNotificationChannel(SensorNotifier.CHANNEL_WATCH).importance)
    }

    /** The lasting notification can always be turned off from where it is. */
    @Test
    fun lastingNotificationHasTurnOff() {
        val n = notifier.watching(emptyList())
        assertEquals(app.getString(R.string.sensor_turn_off), n.actions.single().title)
        assertTrue(n.flags and Notification.FLAG_ONGOING_EVENT != 0)
        assertNotNull(n.contentIntent)
    }
}
