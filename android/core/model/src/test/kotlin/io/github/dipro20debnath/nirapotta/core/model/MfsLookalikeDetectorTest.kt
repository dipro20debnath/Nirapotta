package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class MfsLookalikeDetectorTest {
    private val bkash = MfsReference("bKash", listOf("bkash", "বিকাশ"), "com.bKash.customerapp", setOf("aa".repeat(32)))
    private val rocket = MfsReference("Rocket", listOf("রকেট", "dbbl rocket", "dbbl"), "com.dbbl.mbs.apps.main", emptySet())
    private val detector = MfsLookalikeDetector(listOf(bkash, rocket))

    private val chrome = "com.google.android.packageinstaller"

    private fun app(label: String, pkg: String, installer: String? = chrome, signer: String = "bb".repeat(32), system: Boolean = false) =
        InstalledApp(pkg, label, null, 1, system, installer, null, 0, 0, listOf(signer))

    @Test
    fun sideloadedBkashLookalikeIsImpersonation() {
        val m = detector.check(app("bKash Update", "com.bkash.update.free"))!!
        assertEquals(MfsMatchKind.Impersonation, m.kind)
        assertEquals("bKash", m.reference.name)
    }

    @Test
    fun banglaNameAndPunctuationStillMatch() {
        assertTrue(detector.check(app("বিকাশ অফার ২০২৬", "x.y")) != null)
        assertTrue(detector.check(app("B-Kash Pro", "x.z")) != null)
    }

    @Test
    fun realPackageWithRightCertificateIsFine() {
        assertNull(detector.check(app("bKash", "com.bKash.customerapp", "com.android.vending", "aa".repeat(32))))
    }

    @Test
    fun realPackageWithWrongCertificateIsRepackaged() {
        val m = detector.check(app("bKash", "com.bKash.customerapp", chrome, "cc".repeat(32)))!!
        assertEquals(MfsMatchKind.Repackaged, m.kind)
    }

    @Test
    fun withoutCollectedHashesTheRealPackageIsNotJudged() {
        assertNull(detector.check(app("Rocket", "com.dbbl.mbs.apps.main", chrome)))
    }

    @Test
    fun playStoreAppsAreNeverFlaggedByNameAlone() {
        // Protects the real bKash even if our package name were wrong, and sister apps like bKash Merchant.
        assertNull(detector.check(app("bKash Merchant", "com.bkash.merchant", "com.android.vending")))
    }

    @Test
    fun genericWordsDoNotMatch() {
        assertNull(detector.check(app("Rocket VPN", "com.rocket.vpn")))
        assertNull(detector.check(app("Tap Tap Fish", "com.tap.fish")))
    }

    @Test
    fun shortNamesNeedAWholeWord() {
        assertTrue(detector.check(app("DBBL Mobile", "x.dbbl")) != null)
        assertNull(detector.check(app("Rdbblx tools", "x.q")))
    }

    @Test
    fun systemAppsAreSkipped() {
        assertNull(detector.check(app("bKash", "com.oem.bkash", null, system = true)))
    }

    @Test
    fun wordsKeepBengaliVowelSigns() {
        assertEquals(listOf("বিকাশ", "app"), MfsLookalikeDetector.words("বিকাশ-App"))
        assertFalse(MfsLookalikeDetector.words("বিকাশ").single().length < 5)
    }

    @Test
    fun appFromAnotherStoreIsJudgedOnlyWhenTheOfficialPackageIsKnown() {
        val upay = MfsReference("Upay", listOf("upay"), null, emptySet())
        val d = MfsLookalikeDetector(listOf(upay, bkash))
        // Huawei phones without Play: the real Upay may come from AppGallery; we cannot tell it apart.
        assertNull(d.check(app("Upay", "com.upay.example", installer = "com.huawei.appmarket")))
        // The same name as an APK is still flagged.
        assertEquals(MfsMatchKind.Impersonation, d.check(app("Upay", "com.upay.example"))!!.kind)
        // bKash's package is known, so a differently named package from another store is flagged.
        assertEquals(MfsMatchKind.Impersonation, d.check(app("bKash", "com.bkash.copy", installer = "com.huawei.appmarket"))!!.kind)
    }
}
