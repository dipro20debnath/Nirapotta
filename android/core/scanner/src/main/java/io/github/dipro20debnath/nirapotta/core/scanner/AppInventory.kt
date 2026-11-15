package io.github.dipro20debnath.nirapotta.core.scanner

import android.annotation.SuppressLint
import android.content.Context
import android.content.pm.ApplicationInfo
import android.content.pm.PackageInfo
import android.content.pm.PackageManager
import android.os.Build
import io.github.dipro20debnath.nirapotta.core.model.InstalledApp

/**
 * Lists installed apps with their install source and signing certificates.
 * Needs QUERY_ALL_PACKAGES (declared in the app manifest); without it Android 11+
 * shows only a filtered subset. Runs entirely on the device and never sends the list anywhere.
 */
class AppInventory(context: Context) {
    private val pm: PackageManager = context.applicationContext.packageManager
    private val ownPackage = context.packageName

    fun scan(): List<InstalledApp> =
        installedPackages()
            .asSequence()
            .filter { it.packageName != ownPackage }
            .mapNotNull { info -> runCatching { toInstalledApp(info) }.getOrNull() }
            .sortedBy { it.label.lowercase() }
            .toList()

    // The app module declares QUERY_ALL_PACKAGES; lint cannot see that from this library.
    @SuppressLint("QueryPermissionsNeeded")
    private fun installedPackages(): List<PackageInfo> {
        val flags = PackageManager.GET_SIGNING_CERTIFICATES.toLong()
        return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            pm.getInstalledPackages(PackageManager.PackageInfoFlags.of(flags))
        } else {
            @Suppress("DEPRECATION")
            pm.getInstalledPackages(flags.toInt())
        }
    }

    private fun toInstalledApp(info: PackageInfo): InstalledApp {
        val app = info.applicationInfo
        val isSystem = app != null && (app.flags and (ApplicationInfo.FLAG_SYSTEM or ApplicationInfo.FLAG_UPDATED_SYSTEM_APP)) != 0
        val (installer, initiator) = installSource(info.packageName)
        return InstalledApp(
            packageName = info.packageName,
            label = app?.loadLabel(pm)?.toString() ?: info.packageName,
            versionName = info.versionName,
            versionCode = info.longVersionCode,
            isSystem = isSystem,
            installer = installer,
            initiator = initiator,
            firstInstallMillis = info.firstInstallTime,
            lastUpdateMillis = info.lastUpdateTime,
            signerSha256 = signers(info),
        )
    }

    private fun installSource(packageName: String): Pair<String?, String?> =
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            runCatching {
                val src = pm.getInstallSourceInfo(packageName)
                src.installingPackageName to src.initiatingPackageName
            }.getOrDefault(null to null)
        } else {
            @Suppress("DEPRECATION")
            runCatching { pm.getInstallerPackageName(packageName) }.getOrNull() to null
        }

    /**
     * Certificates that signed the APK as installed (the current key after any v3
     * key rotation). Older keys in the rotation lineage are not listed here.
     */
    private fun signers(info: PackageInfo): List<String> =
        info.signingInfo?.apkContentsSigners.orEmpty().map { CertificateDigest.sha256Hex(it.toByteArray()) }
}
