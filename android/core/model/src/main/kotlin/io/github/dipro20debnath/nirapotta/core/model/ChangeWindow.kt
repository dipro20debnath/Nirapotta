package io.github.dipro20debnath.nirapotta.core.model

/** When a package was installed and last updated, as PackageManager reports it. */
data class PackageStamp(val packageName: String, val firstInstallMillis: Long, val lastUpdateMillis: Long)

/**
 * Which packages are new or updated since the last background check. The check runs
 * every 15 minutes at best (WorkManager's minimum), so it looks back a little further
 * than the last run to cover clock jitter; an app seen twice is harmless, a missed one is not.
 */
object ChangeWindow {
    const val OVERLAP_MILLIS = 2 * 60 * 1000L

    fun changedSince(stamps: List<PackageStamp>, sinceMillis: Long): Set<String> {
        val from = sinceMillis - OVERLAP_MILLIS
        return stamps.filter { it.firstInstallMillis > from || it.lastUpdateMillis > from }.map { it.packageName }.toSet()
    }
}
