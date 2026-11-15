package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Test

class ScoreBandTest {
    @Test
    fun bandEdgesMatchTheDesignSystem() {
        assertEquals(ScoreBand.Excellent, ScoreBand.of(100))
        assertEquals(ScoreBand.Excellent, ScoreBand.of(90))
        assertEquals(ScoreBand.Good, ScoreBand.of(89))
        assertEquals(ScoreBand.Good, ScoreBand.of(75))
        assertEquals(ScoreBand.NeedsAttention, ScoreBand.of(74))
        assertEquals(ScoreBand.NeedsAttention, ScoreBand.of(50))
        assertEquals(ScoreBand.HighRisk, ScoreBand.of(49))
        assertEquals(ScoreBand.HighRisk, ScoreBand.of(25))
        assertEquals(ScoreBand.Critical, ScoreBand.of(24))
        assertEquals(ScoreBand.Critical, ScoreBand.of(0))
    }

    @Test(expected = IllegalArgumentException::class)
    fun rejectsScoresAbove100() {
        ScoreBand.of(101)
    }

    @Test(expected = IllegalArgumentException::class)
    fun rejectsNegativeScores() {
        ScoreBand.of(-1)
    }
}
