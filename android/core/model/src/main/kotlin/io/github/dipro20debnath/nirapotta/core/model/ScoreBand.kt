package io.github.dipro20debnath.nirapotta.core.model

/**
 * The five bands of the security score, from the design system in
 * docs/AEGIS_GUARD_MVP_PLAN.md (section 4). The Windows app uses the same
 * thresholds (Nirapotta.Core.ScoreBand), so a score reads the same on both.
 */
enum class ScoreBand(val min: Int) {
    Excellent(90),
    Good(75),
    NeedsAttention(50),
    HighRisk(25),
    Critical(0);

    companion object {
        fun of(score: Int): ScoreBand {
            require(score in 0..100) { "score must be 0..100, was $score" }
            return entries.first { score >= it.min }
        }
    }
}
