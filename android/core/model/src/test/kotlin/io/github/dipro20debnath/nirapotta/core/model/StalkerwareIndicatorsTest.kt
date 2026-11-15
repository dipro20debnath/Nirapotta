package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class StalkerwareIndicatorsTest {
    private val spy = IocEntry("TheTruthSpy", "stalkerware", setOf("com.systemservice"), setOf("31a6ececd97cf39bc4126b8745cd94a7c30bf81c"))
    private val parental = IocEntry("FamiSafe", "watchware", setOf("com.wondershare.famisafe"), emptySet())
    private val iocs = StalkerwareIndicators(listOf(spy, parental))

    private fun app(pkg: String, sha1: String = "00") =
        InstalledApp(pkg, pkg, null, 1, false, null, null, 0, 0, emptyList(), signerSha1 = listOf(sha1))

    @Test
    fun certificateMatchWinsEvenUnderAnInnocentName() {
        // Stalkerware often renames its package to look like a system service.
        val m = iocs.match(app("com.android.battery.helper", "31A6ECECD97CF39BC4126B8745CD94A7C30BF81C"))!!
        assertEquals("TheTruthSpy", m.entry.name)
        assertTrue(m.byCertificate)
        assertTrue(m.isStalkerware)
    }

    @Test
    fun packageMatchIsWeaker() {
        val m = iocs.match(app("com.systemservice"))!!
        assertFalse(m.byCertificate)
    }

    @Test
    fun watchwareIsNotStalkerware() {
        assertFalse(iocs.match(app("com.wondershare.famisafe"))!!.isStalkerware)
    }

    @Test
    fun cleanAppDoesNotMatch() {
        assertNull(iocs.match(app("com.bKash.customerapp")))
    }
}
