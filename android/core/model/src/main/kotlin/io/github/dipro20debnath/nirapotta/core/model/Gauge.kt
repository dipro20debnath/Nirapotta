package io.github.dipro20debnath.nirapotta.core.model

import kotlin.math.roundToInt

/**
 * The score gauge's arithmetic, shared in spirit with Windows (Nirapotta.Core.GaugeGeometry)
 * and pinned by the same numbers in tests. Angles are degrees clockwise from 3 o'clock, as on
 * screen (y grows downwards); the start angle and full sweep come from the design tokens.
 */
object Gauge {
    /** Arc length for [score] when the whole arc ([fullSweep] degrees) means 100. */
    fun sweep(score: Int, fullSweep: Float): Float = fullSweep * score.coerceIn(0, 100) / 100f

    /** The number shown while the gauge fills: counts up with the arc, ends exactly at [score]. */
    fun shown(progress: Float, score: Int): Int = (score.coerceIn(0, 100) * progress.coerceIn(0f, 1f)).roundToInt()
}

/**
 * docs/MOTION.md: with "Remove animations" (Android sets the animator duration scale to 0)
 * nothing loops and the gauge appears already full. Battery saver sets the same scale on
 * many phones, which is what we want too.
 */
object ReducedMotion {
    fun isOn(animatorDurationScale: Float): Boolean = animatorDurationScale == 0f
}
