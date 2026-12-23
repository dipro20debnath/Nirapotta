package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Test

/** The same numbers as ReassuranceTests on Windows. */
class ReassuranceTest {
    @Test
    fun theTickEndsStill() {
        assertEquals(Reassurance.Frame(0.6f, 0f, 1f, 0f), Reassurance.at(0f))
        assertEquals(Reassurance.Frame(1f, 1f, 1.5f, 0f), Reassurance.at(1f))
        assertEquals(0.175f, Reassurance.at(0.75f).haloAlpha, 0.005f)
    }
}
