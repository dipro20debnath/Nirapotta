package io.github.dipro20debnath.nirapotta.testfixture

import android.app.Activity
import android.os.Bundle
import android.widget.TextView

/** Shows what this app is for. That is all it does. */
class NoticeActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val pad = (24 * resources.displayMetrics.density).toInt()
        setContentView(TextView(this).apply {
            setText(R.string.notice)
            textSize = 18f
            setPadding(pad, pad * 2, pad, pad)
        })
    }
}
