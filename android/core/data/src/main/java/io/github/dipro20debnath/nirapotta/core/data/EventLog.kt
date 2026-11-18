package io.github.dipro20debnath.nirapotta.core.data

import android.content.Context
import io.github.dipro20debnath.nirapotta.core.model.ChainStatus
import io.github.dipro20debnath.nirapotta.core.model.ChainedEvent
import io.github.dipro20debnath.nirapotta.core.model.EventChain
import io.github.dipro20debnath.nirapotta.core.model.EventExport
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.long
import java.io.File
import java.time.Instant
import java.time.temporal.ChronoUnit

/**
 * The phone's hash-chained event log: one JSON object per line in app-private storage
 * (only Nirapotta can read it; Android encrypts app storage on most phones from Android 10).
 * Nothing in it leaves the phone unless the user exports it.
 */
class EventLog(context: Context) {
    private val file = File(context.applicationContext.filesDir, FILE)

    companion object {
        const val FILE = "events.jsonl"

        // The worker and the UI run in the same process; one lock keeps the chain in order.
        private val lock = Mutex()
    }

    /** Null when the log could not be written (full storage): a scan must never fail because of the log. */
    suspend fun append(kind: String, severity: String, message: String): ChainedEvent? = lock.withLock {
        withContext(Dispatchers.IO) {
            try {
                val last = readLines().lastOrNull()?.let(::parse)
                val ts = Instant.now().truncatedTo(ChronoUnit.MILLIS).toString()
                val event = EventChain.next(last, ts, kind, severity, message)
                file.appendText(EventExport.eventJson(event) + "\n", Charsets.UTF_8)
                event
            } catch (_: java.io.IOException) {
                null
            }
        }
    }

    suspend fun readAll(): List<ChainedEvent> = lock.withLock {
        withContext(Dispatchers.IO) {
            try {
                readLines().map { parse(it) ?: broken(it) }
            } catch (_: java.io.IOException) {
                listOf(broken("unreadable"))
            }
        }
    }

    suspend fun verify(): ChainStatus = EventChain.verify(readAll())

    suspend fun export(appVersion: String): String =
        EventExport.build(appVersion, Instant.now().truncatedTo(ChronoUnit.SECONDS).toString(), readAll())

    private fun readLines(): List<String> = if (file.exists()) file.readLines(Charsets.UTF_8).filter { it.isNotBlank() } else emptyList()

    private fun parse(line: String): ChainedEvent? = try {
        val o = Json.parseToJsonElement(line).jsonObject
        fun s(k: String) = o[k]!!.jsonPrimitive.content
        ChainedEvent(o["seq"]!!.jsonPrimitive.long, s("ts"), s("kind"), s("severity"), s("message"), s("prev"), s("hash"))
    } catch (_: Exception) {
        null
    }

    /** A line that is not an event any more (cut or edited by hand) still breaks the chain where it is. */
    private fun broken(line: String) = ChainedEvent(Long.MAX_VALUE, "", "broken", "info", line.take(200), "", "")
}
