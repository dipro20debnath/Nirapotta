package io.github.dipro20debnath.nirapotta.core.scanner

import android.accessibilityservice.AccessibilityServiceInfo
import android.app.AppOpsManager
import android.app.admin.DevicePolicyManager
import android.content.Context
import android.view.accessibility.AccessibilityManager
import androidx.core.app.NotificationManagerCompat
import io.github.dipro20debnath.nirapotta.core.model.Capability
import io.github.dipro20debnath.nirapotta.core.model.CapabilityGrant

/**
 * Which apps currently hold the abilities that banking malware abuses. Uses only
 * public, read-only APIs; nothing here needs a special permission.
 */
class CapabilityAudit(context: Context) {
    private val ctx = context.applicationContext

    /** Package → capabilities that Android confirms are switched on right now. */
    fun systemGrants(): Map<String, Set<CapabilityGrant>> {
        val result = mutableMapOf<String, MutableSet<CapabilityGrant>>()
        fun add(pkg: String, cap: Capability) = result.getOrPut(pkg) { mutableSetOf() }.add(CapabilityGrant(cap, granted = true))

        accessibilityPackages().forEach { add(it, Capability.Accessibility) }
        deviceAdminPackages().forEach { add(it, Capability.DeviceAdmin) }
        NotificationManagerCompat.getEnabledListenerPackages(ctx).forEach { add(it, Capability.NotificationListener) }
        return result
    }

    private fun accessibilityPackages(): Set<String> {
        val am = ctx.getSystemService(AccessibilityManager::class.java) ?: return emptySet()
        return am.getEnabledAccessibilityServiceList(AccessibilityServiceInfo.FEEDBACK_ALL_MASK)
            .mapNotNull { it.resolveInfo?.serviceInfo?.packageName }
            .toSet()
    }

    private fun deviceAdminPackages(): Set<String> {
        val dpm = ctx.getSystemService(DevicePolicyManager::class.java) ?: return emptySet()
        return dpm.activeAdmins.orEmpty().map { it.packageName }.toSet()
    }

    /**
     * Whether another app may draw over others. Android may refuse to tell us
     * (SecurityException) or answer "default"; both mean "not confirmed" (null).
     */
    fun overlayAllowed(uid: Int, packageName: String): Boolean? {
        val ops = ctx.getSystemService(AppOpsManager::class.java) ?: return null
        return try {
            when (ops.unsafeCheckOpNoThrow(AppOpsManager.OPSTR_SYSTEM_ALERT_WINDOW, uid, packageName)) {
                AppOpsManager.MODE_ALLOWED -> true
                AppOpsManager.MODE_IGNORED, AppOpsManager.MODE_ERRORED -> false
                else -> null
            }
        } catch (_: SecurityException) {
            null
        }
    }
}
