package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Test

class InstallSourceTest {
    private fun classify(isSystem: Boolean = false, installer: String? = null, initiator: String? = null) =
        InstallSource.classify(isSystem, installer, initiator)

    @Test
    fun playStoreInstall() {
        assertEquals(InstallSource.PlayStore, classify(installer = "com.android.vending", initiator = "com.android.vending"))
    }

    @Test
    fun preinstalledAppUpdatedByPlayCountsAsPlay() {
        assertEquals(InstallSource.PlayStore, classify(isSystem = true, installer = "com.android.vending"))
    }

    @Test
    fun apkDownloadedInChromeIsSideloaded() {
        // What Android 11+ reports for an APK opened from Chrome's downloads.
        assertEquals(
            InstallSource.Sideloaded,
            classify(installer = "com.google.android.packageinstaller", initiator = "com.android.chrome"),
        )
    }

    @Test
    fun apkInstalledByAFileManagerIsSideloaded() {
        assertEquals(InstallSource.Sideloaded, classify(installer = "com.mi.android.globalFileexplorer"))
    }

    @Test
    fun vendorStoresAreRecognised() {
        assertEquals(InstallSource.OtherStore, classify(installer = "com.sec.android.app.samsungapps"))
        assertEquals(InstallSource.OtherStore, classify(installer = "com.xiaomi.mipicks"))
    }

    @Test
    fun firmwareAppWithoutInstallerIsPreinstalled() {
        assertEquals(InstallSource.PreInstalled, classify(isSystem = true))
    }

    @Test
    fun userAppWithNoInstallerIsUnknown() {
        // Typical for `adb install` on older Android versions.
        assertEquals(InstallSource.Unknown, classify())
    }
}
