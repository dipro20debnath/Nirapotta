package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/** The same numbers as ReassuranceTests on Windows. */
class ReassuranceTest {
    @Test
    fun theTickEndsStill() {
        assertEquals(Reassurance.Frame(0.6f, 0f, 1f, 0f), Reassurance.at(0f))
        assertEquals(Reassurance.Frame(1f, 1f, 1.5f, 0f), Reassurance.at(1f))
        assertEquals(0.175f, Reassurance.at(0.75f).haloAlpha, 0.005f)
    }

    @Test
    fun theMarkIsDrawnFromLeftToRight() {
        assertTrue(Reassurance.markPoints(0f).isEmpty())
        assertEquals(2, Reassurance.markPoints(0.2f).size)
        val whole = Reassurance.markPoints(1f)
        assertEquals(3, whole.size)
        assertEquals(0.73f, whole[2].x, 1e-4f)
        assertEquals(0.36f, whole[2].y, 1e-4f)
    }
}
