package io.github.dipro20debnath.nirapotta.ui

import android.app.admin.DevicePolicyManager
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.provider.Settings
import io.github.dipro20debnath.nirapotta.core.model.DeviceChecks

/**
 * Day 20 on Android: an app cannot change these settings itself, so "Fix" opens the exact
 * Settings screen, best first, falling back to a wider one where a phone maker removed it.
 * Root signs and test keys cannot be fixed from Settings, so they get no button.
 */
internal object DeviceFix {
    fun canFix(flag: String?): Boolean = flag != null && intents(flag) != null

    private fun intents(flag: String): List<Intent>? = when (flag) {
        // Asks the user to set a PIN, pattern or password straight away.
        DeviceChecks.NO_SCREEN_LOCK -> listOf(Intent(DevicePolicyManager.ACTION_SET_NEW_PASSWORD), Intent(Settings.ACTION_SECURITY_SETTINGS))
        DeviceChecks.DEVELOPER_OPTIONS, DeviceChecks.USB_DEBUGGING ->
            listOf(Intent(Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS), Intent(Settings.ACTION_SETTINGS))
        // Not in the public SDK, but most phones have it; About phone otherwise.
        DeviceChecks.PATCH_OLD, DeviceChecks.PATCH_VERY_OLD ->
            listOf(Intent("android.settings.SYSTEM_UPDATE_SETTINGS"), Intent(Settings.ACTION_DEVICE_INFO_SETTINGS), Intent(Settings.ACTION_SETTINGS))
        else -> null
    }

    /** True when a Settings screen opened. */
    fun open(context: Context, flag: String): Boolean {
        for (intent in intents(flag).orEmpty()) {
            try {
                context.startActivity(intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
                return true
            } catch (_: ActivityNotFoundException) {
                // try the next, wider screen
            } catch (_: SecurityException) {
            }
        }
        return false
    }
}
