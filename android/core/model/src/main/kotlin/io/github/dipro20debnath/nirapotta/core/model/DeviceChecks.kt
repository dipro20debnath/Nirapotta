package io.github.dipro20debnath.nirapotta.core.model

import java.time.LocalDate
import java.time.format.DateTimeParseException
import java.time.temporal.ChronoUnit

/**
 * Phone settings that matter for MFS safety, read with public APIs only.
 *
 * @property screenLockSecure a PIN, pattern, password or biometric protects the phone.
 * @property securityPatch Build.VERSION.SECURITY_PATCH, e.g. "2026-10-05"; null if blank.
 * @property suPaths su binaries found at well-known locations (a root sign).
 * @property rootManagers installed root-manager apps such as Magisk (a root sign).
 * @property testKeys the firmware is signed with test keys (custom or modified ROM).
 */
data class DeviceFacts(
    val screenLockSecure: Boolean,
    val securityPatch: String?,
    val developerOptions: Boolean,
    val usbDebugging: Boolean,
    val suPaths: List<String> = emptyList(),
    val rootManagers: List<String> = emptyList(),
    val testKeys: Boolean = false,
)

/**
 * Turns facts into flags that rules match on (data/rules/android.json, "device").
 * Root detection is a heuristic: a determined user can hide root, and a few phones
 * ship test-key builds; the text says "signs of", never "your phone is rooted".
 */
object DeviceChecks {
    const val NO_SCREEN_LOCK = "no-screen-lock"
    const val PATCH_OLD = "patch-old"
    const val PATCH_VERY_OLD = "patch-very-old"
    const val DEVELOPER_OPTIONS = "developer-options"
    const val USB_DEBUGGING = "usb-debugging"
    const val ROOT_SIGNS = "root-signs"
    const val TEST_KEYS = "test-keys"

    /** Phones that still get updates install a patch every month or two. */
    const val PATCH_OLD_DAYS = 90L
    const val PATCH_VERY_OLD_DAYS = 365L

    val SU_PATHS = listOf(
        "/system/bin/su", "/system/xbin/su", "/sbin/su", "/system/su",
        "/system/bin/.ext/su", "/data/local/xbin/su", "/data/local/bin/su", "/su/bin/su",
    )

    val ROOT_MANAGER_PACKAGES = listOf(
        "com.topjohnwu.magisk", "io.github.vvb2060.magisk", "eu.chainfire.supersu",
        "com.koushikdutta.superuser", "me.weishu.kernelsu", "me.bmax.apatch",
    )

    fun flags(f: DeviceFacts, today: LocalDate): Set<String> = buildSet {
        if (!f.screenLockSecure) add(NO_SCREEN_LOCK)
        patchAgeDays(f.securityPatch, today)?.let { age ->
            when {
                age > PATCH_VERY_OLD_DAYS -> add(PATCH_VERY_OLD)
                age > PATCH_OLD_DAYS -> add(PATCH_OLD)
            }
        }
        if (f.usbDebugging) add(USB_DEBUGGING) else if (f.developerOptions) add(DEVELOPER_OPTIONS)
        if (f.suPaths.isNotEmpty() || f.rootManagers.isNotEmpty()) add(ROOT_SIGNS) else if (f.testKeys) add(TEST_KEYS)
    }

    fun patchAgeDays(patch: String?, today: LocalDate): Long? = try {
        patch?.takeIf { it.isNotBlank() }?.let { ChronoUnit.DAYS.between(LocalDate.parse(it), today) }
    } catch (_: DateTimeParseException) {
        null
    }
}
