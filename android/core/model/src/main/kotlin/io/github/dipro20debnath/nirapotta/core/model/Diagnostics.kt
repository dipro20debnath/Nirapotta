package io.github.dipro20debnath.nirapotta.core.model

/**
 * What a tester copies into a bug report. Deliberately small: versions, the phone model,
 * the last score and rule ids. Never app names or package names of the user's apps, never
 * anything from the log's messages.
 */
data class Diagnostics(
    val appVersion: String,
    val versionCode: Long,
    val androidRelease: String,
    val sdk: Int,
    val securityPatch: String,
    val device: String,
    val language: String,
    val consentGiven: Boolean,
    val lastScore: Int?,
    val lastRuleIds: List<String>,
    val logEvents: Int?,
    val logIntact: Boolean?,
) {
    fun text(): String = buildString {
        appendLine("Nirapotta $appVersion ($versionCode)")
        appendLine("Android $androidRelease (API $sdk), patch $securityPatch")
        appendLine("Device: $device")
        appendLine("Language: $language; consent: ${if (consentGiven) "yes" else "no"}")
        appendLine("Last scan: " + (lastScore?.let { "score $it; rules ${lastRuleIds.distinct().sorted().joinToString(",").ifEmpty { "none" }}" } ?: "not run"))
        append("Log: " + (logEvents?.let { "$it events, chain ${if (logIntact == true) "intact" else "BROKEN"}" } ?: "unknown"))
    }
}
