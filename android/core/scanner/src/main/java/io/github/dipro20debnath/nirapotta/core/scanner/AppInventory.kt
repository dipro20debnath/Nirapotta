package io.github.dipro20debnath.nirapotta.core.scanner

import android.annotation.SuppressLint
import android.content.Context
import android.content.pm.ApplicationInfo
import android.content.pm.PackageInfo
import android.content.pm.PackageManager
import android.os.Build
import io.github.dipro20debnath.nirapotta.core.model.CapabilityGrant
import io.github.dipro20debnath.nirapotta.core.model.CapabilityRules
import io.github.dipro20debnath.nirapotta.core.model.InstalledApp
import io.github.dipro20debnath.nirapotta.core.model.PackageStamp

/**
 * Lists installed apps with their install source and signing certificates.
 * Needs QUERY_ALL_PACKAGES (declared in the app manifest); without it Android 11+
 * shows only a filtered subset. Runs entirely on the device and never sends the list anywhere.
 */
class AppInventory(context: Context) {
    private val pm: PackageManager = context.applicationContext.packageManager
    private val ownPackage = context.packageName
    private val audit = CapabilityAudit(context)

    fun scan(): List<InstalledApp> {
        val systemGrants = audit.systemGrants()
        return installedPackages()
            .asSequence()
            .filter { it.packageName != ownPackage }
            .mapNotNull { info -> runCatching { toInstalledApp(info, systemGrants[info.packageName].orEmpty()) }.getOrNull() }
            .sortedBy { it.label.lowercase() }
            .toList()
    }

    /** Cheap pass for the background check: install/update times only, no certificates. */
    @SuppressLint("QueryPermissionsNeeded")
    fun stamps(): List<PackageStamp> {
        val infos = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            pm.getInstalledPackages(PackageManager.PackageInfoFlags.of(0))
        } else {
            @Suppress("DEPRECATION")
            pm.getInstalledPackages(0)
        }
        return infos.filter { it.packageName != ownPackage }.map { PackageStamp(it.packageName, it.firstInstallTime, it.lastUpdateTime) }
    }

    /** Whether the package is still on the phone (after Android's uninstall confirmation closes). */
    fun isInstalled(packageName: String): Boolean = runCatching {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            pm.getPackageInfo(packageName, PackageManager.PackageInfoFlags.of(0))
        } else {
            @Suppress("DEPRECATION")
            pm.getPackageInfo(packageName, 0)
        }
    }.isSuccess

    /** Full details for a few packages (the ones that changed). Missing packages are skipped. */
    fun scan(packageNames: Set<String>): List<InstalledApp> {
        val systemGrants = audit.systemGrants()
        val flags = (PackageManager.GET_SIGNING_CERTIFICATES or PackageManager.GET_PERMISSIONS).toLong()
        return packageNames.mapNotNull { name ->
            runCatching {
                val info = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                    pm.getPackageInfo(name, PackageManager.PackageInfoFlags.of(flags))
                } else {
                    @Suppress("DEPRECATION")
                    pm.getPackageInfo(name, flags.toInt())
                }
                toInstalledApp(info, systemGrants[name].orEmpty())
            }.getOrNull()
        }
    }

    // The app module declares QUERY_ALL_PACKAGES; lint cannot see that from this library.
    @SuppressLint("QueryPermissionsNeeded")
    private fun installedPackages(): List<PackageInfo> {
        val flags = (PackageManager.GET_SIGNING_CERTIFICATES or PackageManager.GET_PERMISSIONS).toLong()
        return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            pm.getInstalledPackages(PackageManager.PackageInfoFlags.of(flags))
        } else {
            @Suppress("DEPRECATION")
            pm.getInstalledPackages(flags.toInt())
        }
    }

    private fun toInstalledApp(info: PackageInfo, systemGrants: Set<CapabilityGrant>): InstalledApp {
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
            signerSha256 = signers(info) { CertificateDigest.sha256Hex(it) },
            signerSha1 = signers(info) { CertificateDigest.sha1Hex(it) },
            capabilities = systemGrants + permissionGrants(info),
        )
    }

    /** SMS (runtime permission, state is reliable) and overlay (app-op, state checked separately). */
    private fun permissionGrants(info: PackageInfo): Set<CapabilityGrant> {
        val names = info.requestedPermissions ?: return emptySet()
        val flags = info.requestedPermissionsFlags
        val requested = names.indices.associate { i ->
            names[i] to (flags != null && (flags[i] and PackageInfo.REQUESTED_PERMISSION_GRANTED) != 0)
        }
        val overlay = if (CapabilityRules.SYSTEM_ALERT_WINDOW in requested) {
            info.applicationInfo?.uid?.let { audit.overlayAllowed(it, info.packageName) }
        } else {
            null
        }
        return CapabilityRules.fromPermissions(requested, overlay)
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
    private fun signers(info: PackageInfo, digest: (ByteArray) -> String): List<String> =
        info.signingInfo?.apkContentsSigners.orEmpty().map { digest(it.toByteArray()) }
}
