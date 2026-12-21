package io.github.dipro20debnath.nirapotta.sensors

import android.content.Context
import android.hardware.camera2.CameraManager
import android.media.AudioManager
import android.media.AudioRecordingConfiguration
import android.os.Handler
import android.os.HandlerThread
import android.os.Process
import io.github.dipro20debnath.nirapotta.core.model.Guess
import io.github.dipro20debnath.nirapotta.core.model.MicrophoneSources
import io.github.dipro20debnath.nirapotta.core.model.Sensor
import io.github.dipro20debnath.nirapotta.core.model.SensorChanges
import io.github.dipro20debnath.nirapotta.core.model.SensorTracker
import io.github.dipro20debnath.nirapotta.core.model.SensorUse

/**
 * Listens to Android's own "camera in use" and "someone is recording" callbacks. Neither needs a
 * permission, and neither opens the camera or microphone: Nirapotta has no permission for those
 * and could not. No polling: nothing runs until Android calls. Everything happens on one
 * background thread, so [SensorTracker] needs no locks.
 *
 * @param onChange called on that thread; the flag is true for what was already on when the watch began.
 */
class SensorSignals(
    context: Context,
    private val guess: (Sensor) -> Guess,
    private val onChange: (changes: SensorChanges, current: List<SensorUse>, baseline: Boolean) -> Unit,
) {
    private val camera = context.getSystemService(CameraManager::class.java)
    private val audio = context.getSystemService(AudioManager::class.java)
    private val thread = HandlerThread("sensor-watch", Process.THREAD_PRIORITY_BACKGROUND)
    private lateinit var handler: Handler
    private val tracker = SensorTracker()
    private val openCameras = mutableSetOf<String>()
    private var baseline = true

    private val cameras = object : CameraManager.AvailabilityCallback() {
        override fun onCameraUnavailable(cameraId: String) {
            openCameras += cameraId
            signal(Sensor.Camera, true)
        }

        override fun onCameraAvailable(cameraId: String) {
            openCameras -= cameraId
            if (openCameras.isEmpty()) signal(Sensor.Camera, false)
        }
    }

    private val recordings = object : AudioManager.AudioRecordingCallback() {
        override fun onRecordingConfigChanged(configs: List<AudioRecordingConfiguration>) = recordingChanged(configs)
    }

    private fun recordingChanged(configs: List<AudioRecordingConfiguration>) =
        // Android gives a silenced app only silence: it is not hearing anything.
        signal(Sensor.Microphone, configs.any { !it.isClientSilenced && MicrophoneSources.isMicrophone(it.clientAudioSource) })

    private fun signal(sensor: Sensor, on: Boolean) {
        val now = System.currentTimeMillis()
        if (on) tracker.on(sensor, now) else tracker.off(sensor, now)
        handler.postDelayed(::settle, if (on) SensorTracker.SETTLE_ON_MILLIS else SensorTracker.SETTLE_OFF_MILLIS)
    }

    private fun settle() {
        val changes = tracker.settle(guess)
        if (!changes.isEmpty) onChange(changes, tracker.current, baseline)
    }

    fun start() {
        thread.start()
        handler = Handler(thread.looper)
        // Android answers at once for every camera, so what is already open is known from the start.
        camera?.registerAvailabilityCallback(cameras, handler)
        audio?.registerAudioRecordingCallback(recordings, handler)
        handler.post { audio?.let { recordingChanged(it.activeRecordingConfigurations) } }
        handler.postDelayed({ settle(); baseline = false }, SensorTracker.SETTLE_ON_MILLIS)
    }

    fun stop() {
        camera?.unregisterAvailabilityCallback(cameras)
        audio?.unregisterAudioRecordingCallback(recordings)
        thread.quitSafely()
    }
}
