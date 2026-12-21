package io.github.dipro20debnath.nirapotta.testfixture

import android.app.Activity
import android.os.Bundle
import android.util.Log
import android.widget.TextView
import java.io.IOException
import java.net.InetSocketAddress
import java.net.Socket
import kotlin.concurrent.thread

/**
 * Sends 2,000,000 bytes to tools/android_e2e.py on the computer running the emulator, then reads
 * what it answers (5,000,000 bytes), and logs "data done". With "delay" it waits first, so that
 * another app can come to the front meanwhile:
 *
 *     am start -n <package>/io.github.dipro20debnath.nirapotta.testfixture.DataActivity --ei port 18765 --ei delay 6
 */
class DataActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val pad = (24 * resources.displayMetrics.density).toInt()
        setContentView(TextView(this).apply {
            setText(R.string.notice)
            textSize = 18f
            setPadding(pad, pad * 2, pad, pad)
        })
        if (savedInstanceState != null) return
        val port = intent.getIntExtra("port", 18765)
        val delay = intent.getIntExtra("delay", 0)
        thread { transfer(port, delay) }
    }

    private fun transfer(port: Int, delaySeconds: Int) {
        Thread.sleep(delaySeconds * 1_000L)
        try {
            Socket().use { s ->
                s.connect(InetSocketAddress("10.0.2.2", port), 10_000)
                s.getOutputStream().write(ByteArray(SEND))
                s.shutdownOutput()
                val buffer = ByteArray(64 * 1024)
                var received = 0L
                while (true) {
                    val n = s.getInputStream().read(buffer)
                    if (n < 0) break
                    received += n
                }
                Log.i(TAG, "data received $received")
                Log.i(TAG, "data done")
            }
        } catch (e: IOException) {
            Log.w(TAG, "no answer: ${e.message}")
        }
    }

    private companion object {
        const val TAG = "NirapottaDataTest"
        const val SEND = 2_000_000
    }
}
