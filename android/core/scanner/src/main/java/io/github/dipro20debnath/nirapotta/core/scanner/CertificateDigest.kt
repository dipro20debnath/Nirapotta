package io.github.dipro20debnath.nirapotta.core.scanner

import java.security.MessageDigest

/** Digests of a DER-encoded signing certificate, as lowercase hex (apksigner's format). */
object CertificateDigest {
    fun sha256Hex(der: ByteArray): String = hex("SHA-256", der)

    /** SHA-1 is broken for collisions, but stalkerware lists (Echap) publish SHA-1 fingerprints, so we match on it too. */
    fun sha1Hex(der: ByteArray): String = hex("SHA-1", der)

    private fun hex(algorithm: String, der: ByteArray): String =
        MessageDigest.getInstance(algorithm).digest(der).joinToString("") { "%02x".format(it) }

    /** "ab12…" → "AB:12:…", the way keytool and most docs show it. */
    fun colonSeparated(hex: String): String = hex.uppercase().chunked(2).joinToString(":")
}
