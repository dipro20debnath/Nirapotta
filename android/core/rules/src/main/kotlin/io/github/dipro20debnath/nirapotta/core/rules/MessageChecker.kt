package io.github.dipro20debnath.nirapotta.core.rules

import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import java.text.Normalizer

/** data/messages/scam-signals.json: one scam signal. */
@Serializable
data class MessageSignalSpec(
    val id: String,
    val severity: String,
    val patterns: List<String>,
    val requires: List<String> = emptyList(),
    val unless: List<String> = emptyList(),
    val title: LocalizedText = LocalizedText(),
    val why: LocalizedText = LocalizedText(),
) {
    val level: LinkSeverity get() = when (severity) {
        "high" -> LinkSeverity.High
        "medium" -> LinkSeverity.Medium
        else -> LinkSeverity.Low
    }
}

@Serializable
data class MessageRules(val signals: List<MessageSignalSpec>) {
    companion object {
        private val json = Json { ignoreUnknownKeys = true }
        fun parse(text: String): MessageRules = json.decodeFromString(serializer(), text)
    }
}

data class MessageReport(val verdict: LinkVerdict, val signals: List<MessageSignalSpec>)

/**
 * Day 19: scam signals in a pasted or shared SMS (Bengali, English, Bengali in Latin letters).
 * Matches requests, not words: a bank's own OTP SMS that says "never share" stays quiet.
 * Rules are data (data/messages), tested against data/messages/message-cases.json.
 */
class MessageChecker(rules: MessageRules) {
    private class Compiled(val spec: MessageSignalSpec, val any: List<Regex>, val all: List<Regex>, val none: List<Regex>)

    private val compiled = rules.signals.map { s ->
        fun c(list: List<String>) = list.map { Regex(it, RegexOption.IGNORE_CASE) }
        Compiled(s, c(s.patterns), c(s.requires), c(s.unless))
    }

    fun check(text: String?): MessageReport {
        if (text.isNullOrBlank() || text.length > LinkChecker.MAX_INPUT) return MessageReport(LinkVerdict.NotALink, emptyList())
        val t = Normalizer.normalize(text, Normalizer.Form.NFC)
        val found = compiled.filter { c ->
            c.any.any { it.containsMatchIn(t) } && c.all.all { it.containsMatchIn(t) } && c.none.none { it.containsMatchIn(t) }
        }.map { it.spec }.sortedWith(compareByDescending<MessageSignalSpec> { it.level }.thenBy { it.id })
        val verdict = when {
            found.any { it.level == LinkSeverity.High } -> LinkVerdict.Danger
            found.any { it.level == LinkSeverity.Medium } -> LinkVerdict.Caution
            else -> LinkVerdict.NoKnownSigns
        }
        return MessageReport(verdict, found)
    }
}
