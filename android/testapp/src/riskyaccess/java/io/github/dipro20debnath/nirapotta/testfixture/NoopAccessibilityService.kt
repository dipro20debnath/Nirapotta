package io.github.dipro20debnath.nirapotta.testfixture

import android.accessibilityservice.AccessibilityService
import android.view.accessibility.AccessibilityEvent

/** Day 24 test fixture: an accessibility service that ignores everything. Its only purpose is to exist. */
class NoopAccessibilityService : AccessibilityService() {
    override fun onAccessibilityEvent(event: AccessibilityEvent?) = Unit

    override fun onInterrupt() = Unit
}
