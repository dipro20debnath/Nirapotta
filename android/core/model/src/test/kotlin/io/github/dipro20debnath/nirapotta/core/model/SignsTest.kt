package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlin.math.hypot

/** Decision 051. The same numbers as SignsTests on Windows. */
class SignsTest {
    @Test
    fun aSignIsDrawnFromNothingToWhole() {
        for (sign in Sign.entries) {
            assertTrue(Signs.drawn(sign, 0f).isEmpty())
            assertEquals(Signs.lines(sign), Signs.drawn(sign, 1f))
            // Inside the round badge, with room for the line's own width.
            Signs.lines(sign).flatten().forEach { assertTrue("$sign $it", hypot(it.x - 0.5f, it.y - 0.5f) < 0.4f) }
        }
    }

    @Test
    fun theTickIsDrawnFromLeftToRight() {
        assertEquals(2, Signs.drawn(Sign.Fine, 0.2f)[0].size)
        val whole = Signs.drawn(Sign.Fine, 1f)[0]
        assertEquals(3, whole.size)
        assertEquals(Signs.Point(0.73f, 0.36f), whole[2])
    }

    @Test
    fun theCrossIsOneLineAndThenTheOther() {
        assertEquals(1, Signs.drawn(Sign.Danger, 0.4f).size)
        val most = Signs.drawn(Sign.Danger, 0.75f)
        assertEquals(2, most.size)
        assertEquals(0.5f, most[1][1].x, 1e-4f)
        assertEquals(0.5f, most[1][1].y, 1e-4f)
    }
}
