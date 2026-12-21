package io.github.dipro20debnath.nirapotta.core.model

import io.github.dipro20debnath.nirapotta.core.model.UsageEvent.Kind
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class SensorUseTest {
    private val call = "com.whatsapp"
    private val recorder = "com.example.recorder"
    private val zoom = Guess(call, GuessReason.OnScreen)
    private val nobody = Guess(null, GuessReason.Unknown)

    // --- tracker ---

    @Test
    fun aVideoCallIsOnePieceOfNews() {
        val t = SensorTracker()
        t.on(Sensor.Camera, 1_000)
        t.on(Sensor.Microphone, 1_300)
        val c = t.settle { zoom }
        assertEquals(listOf(Sensor.Camera, Sensor.Microphone), c.started.map { it.sensor })
        assertTrue(c.finished.isEmpty())
        assertTrue(t.settle { zoom }.isEmpty)
        assertEquals(2, t.current.size)
    }

    @Test
    fun stoppingSaysHowLongAndKeepsTheNameItBeganWith() {
        val t = SensorTracker()
        t.on(Sensor.Camera, 1_000)
        t.settle { zoom }
        t.off(Sensor.Camera, 61_000)
        val changes = t.settle { nobody }
        assertTrue(changes.unseen.isEmpty())
        val done = changes.finished.single()
        assertEquals(60_000L, done.durationMillis)
        assertEquals(zoom, done.guess)
        assertTrue(t.current.isEmpty())
    }

    @Test
    fun switchingCamerasIsNotNews() {
        val t = SensorTracker()
        t.on(Sensor.Camera, 1_000)
        t.settle { zoom }
        t.off(Sensor.Camera, 10_000)
        t.on(Sensor.Camera, 10_600)
        assertTrue(t.settle { nobody }.isEmpty)
        t.off(Sensor.Camera, 21_000)
        assertEquals(20_000L, t.settle { nobody }.finished.single().durationMillis)
    }

    @Test
    fun aUseShorterThanTheWaitIsStillNewsOnce() {
        val t = SensorTracker()
        t.on(Sensor.Microphone, 1_000)
        t.off(Sensor.Microphone, 1_400)
        val c = t.settle { zoom }
        assertTrue(c.started.isEmpty())
        assertEquals(400L, c.finished.single().durationMillis)
        assertEquals(c.finished, c.unseen)
        assertEquals(call, c.finished.single().guess.packageName)
        assertTrue(t.settle { zoom }.isEmpty)
    }

    @Test
    fun aLaterUseIsANewOne() {
        val t = SensorTracker()
        t.on(Sensor.Camera, 1_000)
        t.settle { zoom }
        t.off(Sensor.Camera, 5_000)
        t.on(Sensor.Camera, 5_000 + SensorTracker.REOPEN_MILLIS + 1)
        val c = t.settle { nobody }
        assertEquals(zoom, c.finished.single().guess)
        assertEquals(nobody, c.started.single().guess)
    }

    @Test
    fun repeatedAndUnmatchedSignalsAreHarmless() {
        val t = SensorTracker()
        t.off(Sensor.Camera, 500)
        t.on(Sensor.Camera, 1_000)
        t.on(Sensor.Camera, 2_000)
        assertEquals(1_000L, t.settle { zoom }.started.single().startMillis)
    }

    // --- who was it, probably ---

    private var clock = 0L
    private fun e(pkg: String, kind: Kind, cls: String = "Main") = UsageEvent(pkg, cls, kind, clock++)
    private fun guess(vararg events: UsageEvent, holders: Set<String> = setOf(call, recorder), ignore: Set<String> = setOf("home")) =
        SensorAttribution.guess(events.toList(), ignore) { it in holders }

    @Test
    fun theAppOnTheScreen() {
        assertEquals(Guess(call, GuessReason.OnScreen), guess(e("home", Kind.Resumed), e("home", Kind.Paused), e(call, Kind.Resumed)))
    }

    @Test
    fun anAppWithoutThePermissionIsNeverNamed() {
        assertEquals(nobody, guess(e("com.example.game", Kind.Resumed)))
        // On screen: a game. Running in the background with the permission: the recorder.
        assertEquals(
            Guess(recorder, GuessReason.InBackground),
            guess(e(recorder, Kind.ServiceStarted, "Rec"), e("com.example.game", Kind.Resumed)),
        )
    }

    @Test
    fun theHomeScreenAndNirapottaAreIgnored() {
        assertEquals(nobody, guess(e("home", Kind.Resumed), holders = setOf("home")))
    }

    @Test
    fun anAppThatLeftTheScreenOrStoppedIsNotNamed() {
        assertEquals(nobody, guess(e(call, Kind.Resumed), e(call, Kind.Paused), e("home", Kind.Resumed)))
        assertEquals(nobody, guess(e(recorder, Kind.ServiceStarted), e(recorder, Kind.ServiceStopped)))
        assertEquals(nobody, guess(e(recorder, Kind.ServiceStarted), e("android", Kind.DeviceRestarted)))
    }

    @Test
    fun movingBetweenTheSameAppsScreensKeepsIt() {
        // The new screen resumes before or after the old one pauses, depending on the Android version.
        assertEquals(call, guess(e(call, Kind.Resumed, "Chat"), e(call, Kind.Resumed, "Call"), e(call, Kind.Paused, "Chat")).packageName)
    }

    @Test
    fun twoPossibleBackgroundAppsAreNotGuessed() {
        assertEquals(nobody, guess(e(recorder, Kind.ServiceStarted), e(call, Kind.ServiceStarted)))
    }

    @Test
    fun onASplitScreenTheLatestOneIsNamed() {
        assertEquals(recorder, guess(e(call, Kind.Resumed), e(recorder, Kind.Resumed)).packageName)
    }

    @Test
    fun withoutUsageAccessNobodyIsNamed() {
        assertEquals(Guess(null, GuessReason.NoAccess), SensorAttribution.guess(null, emptySet()) { true })
    }

    // --- history ---

    @Test
    fun historyRoundTripsNewestFirstAndForgets() {
        val day = 86_400_000L
        val now = 100 * day
        val old = SensorUse(Sensor.Camera, zoom, now - 8 * day, now - 8 * day + 5)
        val a = SensorUse(Sensor.Camera, zoom, now - day, now - day + 5)
        val b = SensorUse(Sensor.Microphone, nobody, now - 10, now)
        val lines = SensorHistory.add(SensorHistory.add(emptyList(), listOf(old, a), now - day), listOf(b), now)
        assertEquals(listOf(b, a), SensorHistory.decode(lines))
        assertEquals(1, SensorHistory.keep(lines, now + 6 * day + 10).size)
    }

    @Test
    fun brokenHistoryLinesAreDropped() {
        val now = 10L
        assertTrue(SensorHistory.keep(listOf("", "nonsense", "Camera|OnScreen||1|2", "Camera|Unknown||x|2", "Radio|Unknown||1|2"), now).isEmpty())
    }

    @Test
    fun historyIsBounded() {
        val uses = (0 until 300L).map { SensorUse(Sensor.Camera, nobody, it, it + 1) }
        assertEquals(SensorHistory.MAX, SensorHistory.add(emptyList(), uses, 1_000).size)
    }

    @Test
    fun thePhonesOwnSoundIsNotTheMicrophone() {
        assertTrue(listOf(0, 1, 5, 6, 7, 9, 10).all(MicrophoneSources::isMicrophone))
        assertFalse(listOf(3, 8, 1999).any(MicrophoneSources::isMicrophone))
    }
}
