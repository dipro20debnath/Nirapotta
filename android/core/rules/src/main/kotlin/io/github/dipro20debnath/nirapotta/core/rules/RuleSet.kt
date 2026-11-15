package io.github.dipro20debnath.nirapotta.core.rules

import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json

enum class Severity(val rank: Int) { Low(0), Medium(1), High(2), Critical(3) }

@Serializable
data class LocalizedText(val bn: String = "", val en: String = "") {
    fun get(language: String): String = if (language == "en") en else bn
}

/** All conditions present must hold (AND). Absent conditions are ignored. */
@Serializable
data class AndroidMatch(
    val ioc: String? = null,
    val iocBy: String? = null,
    val mfs: String? = null,
    /** A phone-wide flag from DeviceChecks (e.g. "no-screen-lock"); such a rule never matches an app. */
    val device: String? = null,
    val source: List<String> = emptyList(),
    val granted: List<String> = emptyList(),
    val requested: List<String> = emptyList(),
    val system: Boolean? = null,
)

@Serializable
data class RuleSpec(
    val id: String,
    val severity: String,
    val match: AndroidMatch,
    val title: LocalizedText = LocalizedText(),
    val why: LocalizedText = LocalizedText(),
    val fix: LocalizedText = LocalizedText(),
) {
    val level: Severity get() = Severity.valueOf(severity.replaceFirstChar { it.uppercase() })
}

@Serializable
data class Scoring(
    val critical: Int,
    val high: Int,
    val medium: Int,
    val low: Int,
    val perRuleMaxCount: Int,
    val capWhenCritical: Int,
    val capWhenHigh: Int,
) {
    fun weight(s: Severity): Int = when (s) {
        Severity.Critical -> critical
        Severity.High -> high
        Severity.Medium -> medium
        Severity.Low -> low
    }
}

@Serializable
data class RuleSet(val schemaVersion: Int, val platform: String, val scoring: Scoring, val rules: List<RuleSpec>) {
    companion object {
        private val json = Json { ignoreUnknownKeys = true }

        fun parse(text: String): RuleSet = json.decodeFromString(serializer(), text).also {
            require(it.platform == "android") { "expected android rules, got ${it.platform}" }
        }
    }
}
