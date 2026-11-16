package io.github.dipro20debnath.nirapotta.core.model

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.long
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class EventChainTest {
    private fun vectors(): List<ChainedEvent> =
        Json.parseToJsonElement(File(System.getProperty("event.vectors")).readText()).jsonObject["events"]!!.jsonArray.map {
            val o = it.jsonObject
            fun s(k: String) = o[k]!!.jsonPrimitive.content
            ChainedEvent(o["seq"]!!.jsonPrimitive.long, s("ts"), s("kind"), s("severity"), s("message"), s("prev"), s("hash"))
        }

    @Test
    fun sameHashesAsPythonAndWindows() {
        val events = vectors()
        assertEquals(4, events.size)
        events.forEach { assertEquals(it.hash, EventChain.hash(it.seq, it.ts, it.kind, it.severity, it.message, it.prev)) }
        assertTrue(EventChain.verify(events).ok)
    }

    @Test
    fun editedAndRemovedEventsAreFound() {
        val edited = vectors().toMutableList().also { it[1] = it[1].copy(message = "{}") }
        assertEquals(edited[1].seq, EventChain.verify(edited).firstBadSeq)
        val removed = vectors().toMutableList().also { it.removeAt(1) }
        val status = EventChain.verify(removed)
        assertFalse(status.ok)
        assertEquals(removed[1].seq, status.firstBadSeq)
    }

    @Test
    fun nextContinuesTheChain() {
        val a = EventChain.next(null, "t1", "consent.granted", "info", "")
        val b = EventChain.next(a, "t2", "scan.completed", "high", "স্কোর ২৪")
        assertEquals(EventChain.GENESIS, a.prev)
        assertEquals(a.hash, b.prev)
        assertEquals(2L, b.seq)
        assertTrue(EventChain.verify(listOf(a, b)).ok)
    }

    @Test
    fun exportIsValidJsonWithTheSameEvents() {
        val events = vectors()
        val text = EventExport.build("0.1.0", "2026-11-16T05:00:00Z", events)
        val root = Json.parseToJsonElement(text).jsonObject
        assertEquals("nirapotta-event-log", root["format"]!!.jsonPrimitive.content)
        assertEquals("true", root["chain"]!!.jsonObject["ok"]!!.jsonPrimitive.content)
        val back = root["events"]!!.jsonArray.map { it.jsonObject["message"]!!.jsonPrimitive.content }
        assertEquals(events.map { it.message }, back)
        assertTrue("Bengali stays readable", text.contains("স্কোর"))
        System.getProperty("event.export.out")?.let { File(it).apply { parentFile.mkdirs() }.writeText(text) }
    }
}
