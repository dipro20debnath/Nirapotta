package io.github.dipro20debnath.nirapotta.core.scanner

import org.junit.Assert.assertEquals
import org.junit.Test

class CertificateDigestTest {
    @Test
    fun sha256OfKnownInput() {
        // SHA-256("abc"), FIPS 180-2 test vector.
        assertEquals(
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            CertificateDigest.sha256Hex("abc".toByteArray()),
        )
    }

    @Test
    fun sha1OfKnownInput() {
        // SHA-1("abc"), FIPS 180-2 test vector.
        assertEquals("a9993e364706816aba3e25717850c26c9cd0d89d", CertificateDigest.sha1Hex("abc".toByteArray()))
    }

    @Test
    fun colonFormatMatchesKeytool() {
        assertEquals("BA:78:16:BF", CertificateDigest.colonSeparated("ba7816bf"))
    }
}
