package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class GaugeTest {
    @Test
    fun sweepIsProportionalAndClamped() {
        assertEquals(0f, Gauge.sweep(0, 270f), 0f)
        assertEquals(135f, Gauge.sweep(50, 270f), 0f)
        assertEquals(270f, Gauge.sweep(100, 270f), 0f)
        assertEquals(270f, Gauge.sweep(140, 270f), 0f)
        assertEquals(0f, Gauge.sweep(-5, 270f), 0f)
    }

    @Test
    fun numberCountsUpAndLandsOnTheScore() {
        assertEquals(0, Gauge.shown(0f, 87))
        assertEquals(44, Gauge.shown(0.5f, 87))
        assertEquals(87, Gauge.shown(1f, 87))
        assertEquals(87, Gauge.shown(1.2f, 87)) // spring overshoot never shows 104
    }

    @Test
    fun reducedMotionOnlyWhenAnimationsAreOff() {
        assertTrue(ReducedMotion.isOn(0f))
        assertFalse(ReducedMotion.isOn(1f))
        assertFalse(ReducedMotion.isOn(0.5f))
    }
}
