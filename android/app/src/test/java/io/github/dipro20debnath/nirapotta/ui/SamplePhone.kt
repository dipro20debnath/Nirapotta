package io.github.dipro20debnath.nirapotta.ui

import android.content.Context
import io.github.dipro20debnath.nirapotta.background.AppAnalyzer
import io.github.dipro20debnath.nirapotta.core.model.Capability
import io.github.dipro20debnath.nirapotta.core.model.CapabilityGrant
import io.github.dipro20debnath.nirapotta.core.model.DeviceChecks
import io.github.dipro20debnath.nirapotta.core.model.InstalledApp
import java.security.MessageDigest

/**
 * A made-up phone for screen tests and store screenshots: a sideloaded app with Accessibility
 * and SMS, a fake "bKash" from outside Play, an ordinary app from Play, no screen lock, USB
 * debugging on. Package names are under com.example; certificates are made-up hashes.
 */
object SamplePhone {
    const val SIDELOADED = "com.example.screenhelper"
    const val FAKE_MFS = "com.example.bkash.bonus"

    fun scan(context: Context): InventoryState.Done {
        fun app(pkg: String, label: String, installer: String?, version: String, vararg caps: Capability) = InstalledApp(
            packageName = pkg, label = label, versionName = version, versionCode = 1, isSystem = false,
            installer = installer, initiator = null, firstInstallMillis = INSTALLED, lastUpdateMillis = INSTALLED,
            signerSha256 = listOf(madeUpCertificate(pkg)), capabilities = caps.map { CapabilityGrant(it, true) }.toSet(),
        )
        val apps = listOf(
            app(SIDELOADED, "Screen Helper", "com.google.android.packageinstaller", "2.3", Capability.Accessibility, Capability.Sms),
            app(FAKE_MFS, "bKash", "com.google.android.packageinstaller", "5.1.0"),
            app("com.example.notes", "Notes", "com.android.vending", "1.0"),
        )
        val flags = setOf(DeviceChecks.NO_SCREEN_LOCK, DeviceChecks.USB_DEBUGGING)
        val r = AppAnalyzer(context).analyze(apps, flags)
        return InventoryState.Done(apps, r.iocMatches, r.assessment, 900, r.mfsMatches)
    }

    /** 21 November 2026, 10:00 in Dhaka. */
    private const val INSTALLED = 1_795_233_600_000L

    private fun madeUpCertificate(seed: String): String =
        MessageDigest.getInstance("SHA-256").digest("sample:$seed".toByteArray()).joinToString("") { "%02x".format(it) }
}
