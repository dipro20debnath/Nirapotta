package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.time.ZoneId
import java.time.ZonedDateTime

class DataUseTest {
    private val dhaka = ZoneId.of("Asia/Dhaka")
    private val now = ZonedDateTime.of(2026, 12, 21, 15, 30, 0, 0, dhaka).toInstant().toEpochMilli()

    private fun start(period: DataPeriod) = java.time.Instant.ofEpochMilli(period.startMillis(now, dhaka)).atZone(dhaka).toLocalDateTime().toString()

    @Test
    fun periodsBeginAtMidnightHere() {
        assertEquals("2026-12-21T00:00", start(DataPeriod.Today))
        assertEquals("2026-12-15T00:00", start(DataPeriod.Week))
        assertEquals("2026-11-22T00:00", start(DataPeriod.Month))
    }

    @Test
    fun addsUpEachAppMostFirst() {
        val list = DataUse.perApp(
            listOf(
                DataSample(10_100, mobile = true, onScreen = true, received = 500, sent = 100),
                DataSample(10_100, mobile = false, onScreen = false, received = 50, sent = 10),
                DataSample(10_200, mobile = false, onScreen = true, received = 9_000, sent = 1),
                DataSample(10_300, mobile = false, onScreen = true, received = 0, sent = 0),
            ),
        )
        assertEquals(listOf(10_200, 10_100), list.map { it.uid })
        assertEquals(AppData(10_100, mobile = 600, wifi = 60, sent = 110, background = 60), list[1])
        assertEquals(660, list[1].total)
    }

    @Test
    fun androidItselfIsOneRowButHotspotAndRemovedAppsAreNot() {
        val list = DataUse.perApp(listOf(0, 1000, 1051, DataUse.REMOVED, DataUse.HOTSPOT, 1_010_100).map { DataSample(it, true, false, 10, 0) })
        assertEquals(setOf(DataUse.SYSTEM, DataUse.REMOVED, DataUse.HOTSPOT, 1_010_100), list.map { it.uid }.toSet())
        assertEquals(30, list.first().total)
    }

    @Test
    fun saysWhatGrewSinceTheLastLook() {
        fun app(uid: Int, bytes: Long) = AppData(uid, bytes, 0, 0, 0)
        val grew = DataUse.since(listOf(app(1, 1_000_000), app(2, 5)), listOf(app(1, 3_000_000), app(2, 100), app(3, 60_000)))
        assertEquals(mapOf(1 to 2_000_000L, 3 to 60_000L), grew)
        // A new period can hold less than the old one: never a negative "just now".
        assertTrue(DataUse.since(listOf(app(1, 9_000_000)), listOf(app(1, 10))).isEmpty())
    }
}
