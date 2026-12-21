package io.github.dipro20debnath.nirapotta.testfixture

import android.Manifest
import android.app.Activity
import android.content.pm.PackageManager
import android.hardware.camera2.CameraDevice
import android.hardware.camera2.CameraManager
import android.media.AudioFormat
import android.media.AudioRecord
import android.media.MediaRecorder
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.util.Log
import android.widget.TextView

/**
 * Opens the camera, the microphone or both while it is on the screen, then lets go and closes.
 * No picture is taken and the sound is never read. The log lines "camera on", "microphone off"...
 * are what tools/android_e2e.py measures Nirapotta's notification against.
 *
 *     am start -n <package>/io.github.dipro20debnath.nirapotta.testfixture.SensorActivity --es use camera --ei seconds 6
 */
class SensorActivity : Activity() {
    private val handler = Handler(Looper.getMainLooper())
    private var camera: CameraDevice? = null
    private var recorder: AudioRecord? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val pad = (24 * resources.displayMetrics.density).toInt()
        setContentView(TextView(this).apply {
            setText(R.string.notice)
            textSize = 18f
            setPadding(pad, pad * 2, pad, pad)
        })
        val missing = arrayOf(Manifest.permission.CAMERA, Manifest.permission.RECORD_AUDIO)
            .filter { checkSelfPermission(it) != PackageManager.PERMISSION_GRANTED }
        if (missing.isEmpty()) begin() else requestPermissions(missing.toTypedArray(), 1)
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        begin()
    }

    private fun begin() {
        val use = intent.getStringExtra("use") ?: "both"
        // After the first frame: Android opens both only for an app that is really on the screen.
        handler.postDelayed({
            try {
                if (use != "microphone") openCamera()
                if (use != "camera") openMicrophone()
            } catch (e: SecurityException) {
                Log.w(TAG, "refused: ${e.message}")
            }
        }, 1_000)
        handler.postDelayed(::finish, 1_000 + intent.getIntExtra("seconds", 10) * 1_000L)
    }

    @Throws(SecurityException::class)
    private fun openCamera() {
        val manager = getSystemService(CameraManager::class.java)
        val id = manager.cameraIdList.firstOrNull() ?: run { Log.w(TAG, "no camera"); return }
        manager.openCamera(id, object : CameraDevice.StateCallback() {
            override fun onOpened(device: CameraDevice) {
                camera = device
                Log.i(TAG, "camera on")
            }

            override fun onDisconnected(device: CameraDevice) = device.close()

            override fun onError(device: CameraDevice, error: Int) {
                Log.w(TAG, "camera error $error")
                device.close()
            }
        }, handler)
    }

    @Throws(SecurityException::class)
    private fun openMicrophone() {
        val size = AudioRecord.getMinBufferSize(RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT)
        recorder = AudioRecord(MediaRecorder.AudioSource.MIC, RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT, size * 2).also {
            if (it.state != AudioRecord.STATE_INITIALIZED) {
                Log.w(TAG, "no microphone")
                return
            }
            it.startRecording()
            Log.i(TAG, "microphone on")
        }
    }

    override fun onDestroy() {
        handler.removeCallbacksAndMessages(null)
        camera?.let { it.close(); Log.i(TAG, "camera off") }
        recorder?.let { it.release(); Log.i(TAG, "microphone off") }
        super.onDestroy()
    }

    private companion object {
        const val TAG = "NirapottaSensorTest"
        const val RATE = 16_000
    }
}
