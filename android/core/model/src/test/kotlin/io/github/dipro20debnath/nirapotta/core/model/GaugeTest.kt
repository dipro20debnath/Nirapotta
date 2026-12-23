package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class GaugeTest {
    @Test
    fun sweepIsProportionalAndClamped() {
        assertEquals(0f, Gauge.sweep(0f, 270f), 0f)
        assertEquals(135f, Gauge.sweep(50f, 270f), 0f)
        assertEquals(270f, Gauge.sweep(100f, 270f), 0f)
        assertEquals(270f, Gauge.sweep(140f, 270f), 0f)
        assertEquals(0f, Gauge.sweep(-5f, 270f), 0f)
    }

    /** Decision 051: from the score shown before, down as well as up. */
    @Test
    fun numberGoesFromTheOldScoreToTheNew() {
        fun shown(from: Int, score: Int, progress: Float) = Gauge.shown(Gauge.value(from, score, progress))
        assertEquals(0, shown(0, 87, 0f))
        assertEquals(44, shown(0, 87, 0.5f))
        assertEquals(87, shown(0, 87, 1f))
        assertEquals(87, shown(0, 87, 1.2f)) // spring overshoot never shows 104
        assertEquals(60, shown(60, 72, 0f))
        assertEquals(66, shown(60, 72, 0.5f))
        assertEquals(72, shown(60, 72, 1f))
        assertEquals(61, shown(80, 41, 0.5f))
        assertEquals(41, shown(80, 41, 1f))
        assertEquals(100, shown(-5, 140, 1f))
    }

    @Test
    fun reducedMotionOnlyWhenAnimationsAreOff() {
        assertTrue(ReducedMotion.isOn(0f))
        assertFalse(ReducedMotion.isOn(1f))
        assertFalse(ReducedMotion.isOn(0.5f))
    }
}
