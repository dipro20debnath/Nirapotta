package io.github.dipro20debnath.nirapotta.core.model

/**
 * One installed app as the scanner sees it. Built from PackageManager on the
 * phone; kept as plain data so the risk rules (Day 6) can be tested on the JVM.
 *
 * @property signerSha256 SHA-256 of each signing certificate, lowercase hex without
 *   separators (the same form `apksigner verify --print-certs` prints).
 * @property signerSha1 SHA-1 of the same certificates; stalkerware indicator lists use it.
 * @property capabilities powerful abilities the app holds or asks for (Day 5 audit).
 * @property installer package that installed the app (Android 11+: installingPackageName).
 * @property initiator package that started the install, e.g. Chrome for a downloaded APK
 *   (Android 11+ only; null before).
 */
data class InstalledApp(
    val packageName: String,
    val label: String,
    val versionName: String?,
    val versionCode: Long,
    val isSystem: Boolean,
    val installer: String?,
    val initiator: String?,
    val firstInstallMillis: Long,
    val lastUpdateMillis: Long,
    val signerSha256: List<String>,
    val signerSha1: List<String> = emptyList(),
    val capabilities: Set<CapabilityGrant> = emptySet(),
) {
    val grantedCapabilities: Set<Capability> get() = capabilities.filter { it.granted }.map { it.capability }.toSet()

    val source: InstallSource get() = InstallSource.classify(isSystem, installer, initiator)

    /**
     * Part of the phone's firmware, even if Google Play has updated it since. Android lets
     * only an update signed with the same key replace a firmware app, so its identity holds.
     */
    val cameWithPhone: Boolean get() = isSystem

    /** For lists and counts: a firmware app stays "came with the phone" after a Play update. */
    val listSource: InstallSource get() = if (cameWithPhone) InstallSource.PreInstalled else source

    /**
     * Powerful abilities worth a "!": only on apps someone installed. Firmware apps such as
     * Google Play Protect or Android Auto need these abilities to work, and warning about
     * them taught people to ignore warnings (seen on a real phone, day 14).
     */
    val capabilityConcern: Boolean get() = !cameWithPhone && grantedCapabilities.isNotEmpty()
}

enum class InstallSource {
    /** Installed or updated by Google Play. */
    PlayStore,

    /** Another known app store (Samsung, Huawei, Xiaomi, Oppo, Vivo, Amazon, F-Droid). */
    OtherStore,

    /** Part of the phone's firmware. */
    PreInstalled,

    /** An APK file opened from a browser, file manager or chat app: how SikkahBot spreads. */
    Sideloaded,

    /** Installed over USB with adb, or the installer cannot be determined. */
    Unknown;

    companion object {
        const val PLAY_STORE = "com.android.vending"

        /** Package names of app stores, by vendor. Checked against the installer. */
        val KNOWN_STORES: Map<String, String> = mapOf(
            "com.sec.android.app.samsungapps" to "Galaxy Store",
            "com.huawei.appmarket" to "Huawei AppGallery",
            "com.xiaomi.market" to "Xiaomi GetApps",
            "com.xiaomi.mipicks" to "Xiaomi GetApps",
            "com.heytap.market" to "OPPO App Market",
            "com.oppo.market" to "OPPO App Market",
            "com.vivo.appstore" to "vivo App Store",
            "com.amazon.venezia" to "Amazon Appstore",
            "org.fdroid.fdroid" to "F-Droid",
        )

        /** The system installer UI: whatever started it (browser, file manager, chat app) is the real source. */
        val PACKAGE_INSTALLERS = setOf(
            "com.google.android.packageinstaller",
            "com.android.packageinstaller",
            "com.samsung.android.packageinstaller",
            "com.miui.packageinstaller",
        )

        fun classify(isSystem: Boolean, installer: String?, initiator: String?): InstallSource = when {
            installer == PLAY_STORE -> PlayStore
            installer != null && installer in KNOWN_STORES -> OtherStore
            installer != null && installer in PACKAGE_INSTALLERS -> Sideloaded
            // An APK installed by some other app (a browser or file manager with install permission).
            installer != null && installer != "adb" -> if (isSystem) PreInstalled else Sideloaded
            isSystem -> PreInstalled
            initiator != null -> Sideloaded
            else -> Unknown
        }
    }
}
