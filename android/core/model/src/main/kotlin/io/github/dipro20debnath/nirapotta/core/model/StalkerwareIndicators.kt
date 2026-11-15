package io.github.dipro20debnath.nirapotta.core.model

/** One family from Echap's stalkerware-indicators (CC BY 4.0). */
data class IocEntry(val name: String, val type: String, val packages: Set<String>, val certSha1: Set<String>)

/**
 * @property byCertificate true when the signing certificate matched: the strongest signal,
 *   because only the vendor holds that key. A package-name match alone could be a lookalike.
 */
data class IocMatch(val entry: IocEntry, val byCertificate: Boolean) {
    /** "watchware" is disclosed monitoring (parental control); "stalkerware" hides itself. */
    val isStalkerware: Boolean get() = entry.type == "stalkerware"
}

class StalkerwareIndicators(entries: List<IocEntry>) {
    private val byCert = entries.flatMap { e -> e.certSha1.map { it.lowercase() to e } }.toMap()
    private val byPackage = entries.flatMap { e -> e.packages.map { it to e } }.toMap()

    val size: Int = entries.size

    fun match(app: InstalledApp): IocMatch? {
        app.signerSha1.firstNotNullOfOrNull { byCert[it.lowercase()] }?.let { return IocMatch(it, byCertificate = true) }
        return byPackage[app.packageName]?.let { IocMatch(it, byCertificate = false) }
    }

    companion object {
        val EMPTY = StalkerwareIndicators(emptyList())
    }
}
