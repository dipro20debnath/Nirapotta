package io.github.dipro20debnath.nirapotta.core.scanner

import android.app.KeyguardManager
import android.content.Context
import android.content.pm.PackageManager
import android.os.Build
import android.provider.Settings
import io.github.dipro20debnath.nirapotta.core.model.DeviceChecks
import io.github.dipro20debnath.nirapotta.core.model.DeviceFacts
import java.io.File

/** Reads phone settings with public APIs. No permission needed. */
class DeviceInspector(context: Context) {
    private val ctx = context.applicationContext

    fun facts(): DeviceFacts {
        val resolver = ctx.contentResolver
        return DeviceFacts(
            screenLockSecure = ctx.getSystemService(KeyguardManager::class.java)?.isDeviceSecure ?: true,
            securityPatch = Build.VERSION.SECURITY_PATCH,
            developerOptions = Settings.Global.getInt(resolver, Settings.Global.DEVELOPMENT_SETTINGS_ENABLED, 0) == 1,
            usbDebugging = Settings.Global.getInt(resolver, Settings.Global.ADB_ENABLED, 0) == 1,
            suPaths = DeviceChecks.SU_PATHS.filter { runCatching { File(it).exists() }.getOrDefault(false) },
            rootManagers = DeviceChecks.ROOT_MANAGER_PACKAGES.filter(::installed),
            testKeys = Build.TAGS?.contains("test-keys") == true,
        )
    }

    private fun installed(pkg: String): Boolean = runCatching {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            ctx.packageManager.getPackageInfo(pkg, PackageManager.PackageInfoFlags.of(0))
        } else {
            @Suppress("DEPRECATION")
            ctx.packageManager.getPackageInfo(pkg, 0)
        }
        true
    }.getOrDefault(false)
}
