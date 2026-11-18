package io.github.dipro20debnath.nirapotta.core.model

/** One official MFS or bank app from data/mfs-apps.json. */
data class MfsReference(
    val name: String,
    val namesToMatch: List<String>,
    val packageName: String?,
    val certSha256: Set<String>,
)

enum class MfsMatchKind {
    /** Looks like the official app by name but is a different app from outside Play. */
    Impersonation,

    /** Has the official package name but a different signing certificate: a modified copy. */
    Repackaged,
}

data class MfsMatch(val reference: MfsReference, val kind: MfsMatchKind)

/**
 * Finds apps that pretend to be bKash, Nagad, Rocket and others (SikkahBot's
 * "scholarship" APKs and "bKash update" lures).
 *
 * Safety by design: a Play Store app is never flagged by name alone, so a mistake in
 * our package list cannot mark the real bKash as fake. Certificate checks run only for
 * apps whose official hashes are collected (docs/MFS_CERTS.md).
 */
class MfsLookalikeDetector(private val references: List<MfsReference>) {

    fun check(app: InstalledApp): MfsMatch? {
        if (app.isSystem) return null
        val ref = references.firstOrNull { nameMatches(app.label, it.namesToMatch) } ?: return null
        if (ref.packageName != null && app.packageName == ref.packageName) {
            val known = ref.certSha256.map { it.lowercase() }.toSet()
            return if (known.isNotEmpty() && app.signerSha256.none { it.lowercase() in known }) MfsMatch(ref, MfsMatchKind.Repackaged) else null
        }
        return when {
            app.source == InstallSource.PlayStore -> null
            // Without the official package name we cannot tell the real app on Huawei AppGallery
            // or Galaxy Store (phones without Google Play) from a copy there; flag only APKs.
            app.source == InstallSource.OtherStore && ref.packageName == null -> null
            else -> MfsMatch(ref, MfsMatchKind.Impersonation)
        }
    }

    companion object {
        /** Names this long or longer match anywhere in the label; shorter ones must be a whole word. */
        const val SUBSTRING_MIN = 5

        fun nameMatches(label: String, needles: List<String>): Boolean {
            val words = words(label)
            val joined = words.joinToString("")
            return needles.any { needle ->
                val n = words(needle).joinToString("")
                n.isNotEmpty() && if (n.length >= SUBSTRING_MIN) n in joined else n in words
            }
        }

        /** Lower-case words; keeps Bengali vowel signs (combining marks), drops punctuation and spaces. */
        fun words(text: String): List<String> {
            val out = mutableListOf<String>()
            val cur = StringBuilder()
            for (ch in text.lowercase()) {
                val type = Character.getType(ch)
                val keep = ch.isLetterOrDigit() || type == Character.NON_SPACING_MARK.toInt() || type == Character.COMBINING_SPACING_MARK.toInt()
                if (keep) cur.append(ch) else if (cur.isNotEmpty()) { out += cur.toString(); cur.clear() }
            }
            if (cur.isNotEmpty()) out += cur.toString()
            return out
        }
    }
}
