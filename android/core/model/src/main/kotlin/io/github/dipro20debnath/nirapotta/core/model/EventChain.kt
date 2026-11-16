package io.github.dipro20debnath.nirapotta.core.model

import java.security.MessageDigest

/** One event as it is chained, stored and exported (data/schemas/event-log.schema.json). */
data class ChainedEvent(
    val seq: Long,
    val ts: String,
    val kind: String,
    val severity: String,
    val message: String,
    val prev: String,
    val hash: String,
)

data class ChainStatus(val ok: Boolean, val count: Int, val head: String, val firstBadSeq: Long? = null, val problem: String? = null)

/**
 * The hash chain shared with Windows and tools/event_chain.py (docs/EVENT_LOG.md):
 * SHA-256 over "NIRAPOTTA-EVENT-1\n" seq "\n" ts "\n" kind "\n" severity "\n" message "\n" prev.
 * It shows that an event was edited or removed from the middle; it cannot stop someone who
 * rewrites the whole chain (on a rooted phone), so it is evidence, not a lock.
 */
object EventChain {
    const val TAG = "NIRAPOTTA-EVENT-1"
    val GENESIS = "0".repeat(64)
    val SEVERITIES = listOf("info", "low", "medium", "high", "critical")

    fun hash(seq: Long, ts: String, kind: String, severity: String, message: String, prev: String): String {
        val text = listOf(TAG, seq.toString(), ts, kind, severity, message, prev).joinToString("\n")
        return MessageDigest.getInstance("SHA-256").digest(text.toByteArray(Charsets.UTF_8)).joinToString("") { "%02x".format(it) }
    }

    /** The next event after [previous] (null: the first one). */
    fun next(previous: ChainedEvent?, ts: String, kind: String, severity: String, message: String): ChainedEvent {
        require(severity in SEVERITIES) { "unknown severity $severity" }
        val seq = (previous?.seq ?: 0) + 1
        val prev = previous?.hash ?: GENESIS
        return ChainedEvent(seq, ts, kind, severity, message, prev, hash(seq, ts, kind, severity, message, prev))
    }

    fun verify(events: List<ChainedEvent>, firstPrev: String = GENESIS): ChainStatus {
        var prev = firstPrev
        var lastSeq = 0L
        events.forEachIndexed { i, e ->
            val bad = when {
                e.seq <= lastSeq -> "seq does not increase"
                e.prev != prev -> "an event before this one was removed or changed"
                e.hash != hash(e.seq, e.ts, e.kind, e.severity, e.message, e.prev) -> "this event was edited"
                else -> null
            }
            if (bad != null) return ChainStatus(false, i, prev, e.seq, bad)
            prev = e.hash
            lastSeq = e.seq
        }
        return ChainStatus(true, events.size, prev)
    }
}

/** The export file, same format as Windows; check it with tools/event_chain.py verify. */
object EventExport {
    const val FORMAT = "nirapotta-event-log"

    fun build(appVersion: String, exportedAt: String, events: List<ChainedEvent>): String {
        val status = EventChain.verify(events)
        val head = events.lastOrNull()?.hash ?: EventChain.GENESIS
        val sb = StringBuilder()
        sb.append("{\n \"format\": ").append(q(FORMAT))
            .append(",\n \"version\": 1,\n \"platform\": \"android\",\n \"appVersion\": ").append(q(appVersion))
            .append(",\n \"exportedAt\": ").append(q(exportedAt))
            .append(",\n \"chain\": {\"ok\": ").append(status.ok).append(", \"count\": ").append(events.size)
            .append(", \"head\": ").append(q(head))
        if (!status.ok) sb.append(", \"problem\": ").append(q("${status.problem} at ${status.firstBadSeq}"))
        sb.append("},\n \"events\": [")
        events.forEachIndexed { i, e ->
            if (i > 0) sb.append(',')
            sb.append("\n  ").append(eventJson(e))
        }
        sb.append("\n ]\n}\n")
        return sb.toString()
    }

    fun eventJson(e: ChainedEvent): String =
        "{\"seq\": ${e.seq}, \"ts\": ${q(e.ts)}, \"kind\": ${q(e.kind)}, \"severity\": ${q(e.severity)}, " +
            "\"message\": ${q(e.message)}, \"prev\": ${q(e.prev)}, \"hash\": ${q(e.hash)}}"

    /** JSON string literal; non-ASCII stays as UTF-8 so Bengali is readable. */
    fun q(s: String): String {
        val sb = StringBuilder(s.length + 2).append('"')
        for (c in s) {
            when {
                c == '"' -> sb.append("\\\"")
                c == '\\' -> sb.append("\\\\")
                c == '\n' -> sb.append("\\n")
                c == '\r' -> sb.append("\\r")
                c == '\t' -> sb.append("\\t")
                c < ' ' -> sb.append("\\u%04x".format(c.code))
                else -> sb.append(c)
            }
        }
        return sb.append('"').toString()
    }
}
