package io.github.dipro20debnath.nirapotta.core.model

/**
 * Abilities that let an app act for the user or read what others show. SikkahBot
 * (Cyble, Aug 2025) needs Accessibility to type PINs into bKash/Nagad and SMS to
 * catch one-time codes; overlay and notification access serve the same purpose.
 */
enum class Capability {
    /** Reads the screen and taps buttons in other apps. */
    Accessibility,

    /** Can lock or wipe the phone and resist uninstall. */
    DeviceAdmin,

    /** Reads every notification, including OTP messages. */
    NotificationListener,

    /** Draws over other apps: fake login screens on top of bKash. */
    Overlay,

    /** Reads or receives SMS. */
    Sms,
}

/**
 * @property granted true when Android confirms the app has it now; false when the app
 *   only declares it and Android does not let us see whether the user allowed it (overlay).
 */
data class CapabilityGrant(val capability: Capability, val granted: Boolean)

object CapabilityRules {
    const val READ_SMS = "android.permission.READ_SMS"
    const val RECEIVE_SMS = "android.permission.RECEIVE_SMS"
    const val SEND_SMS = "android.permission.SEND_SMS"
    const val SYSTEM_ALERT_WINDOW = "android.permission.SYSTEM_ALERT_WINDOW"

    private val SMS = setOf(READ_SMS, RECEIVE_SMS, SEND_SMS)

    /**
     * From an app's declared permissions (name → granted now). SMS permissions are
     * runtime permissions, so "granted" is reliable. Overlay is an app-op whose state
     * for other apps is hidden, so it counts as granted only when [overlayAllowed] says so.
     */
    fun fromPermissions(requested: Map<String, Boolean>, overlayAllowed: Boolean?): Set<CapabilityGrant> = buildSet {
        val sms = requested.filterKeys { it in SMS }
        if (sms.isNotEmpty()) add(CapabilityGrant(Capability.Sms, sms.values.any { it }))
        if (SYSTEM_ALERT_WINDOW in requested) add(CapabilityGrant(Capability.Overlay, overlayAllowed == true))
    }
}
