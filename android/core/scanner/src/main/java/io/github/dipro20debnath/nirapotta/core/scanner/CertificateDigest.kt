package io.github.dipro20debnath.nirapotta.core.scanner

import java.security.MessageDigest

/** SHA-256 of a DER-encoded signing certificate, as lowercase hex (apksigner's format). */
object CertificateDigest {
    fun sha256Hex(der: ByteArray): String =
        MessageDigest.getInstance("SHA-256").digest(der).joinToString("") { "%02x".format(it) }

    /** "ab12…" → "AB:12:…", the way keytool and most docs show it. */
    fun colonSeparated(hex: String): String = hex.uppercase().chunked(2).joinToString(":")
}
