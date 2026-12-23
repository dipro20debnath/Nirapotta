package io.github.dipro20debnath.nirapotta.core.model

import kotlin.math.roundToInt

/**
 * The score gauge's arithmetic, shared in spirit with Windows (Nirapotta.Core.GaugeGeometry)
 * and pinned by the same numbers in tests. Angles are degrees clockwise from 3 o'clock, as on
 * screen (y grows downwards); the start angle and full sweep come from the design tokens.
 */
object Gauge {
    /**
     * Where the gauge stands at [progress] (0 to 1) on its way from the score shown before to the
     * new one (decision 051); the first score comes from 0.
     */
    fun value(from: Int, score: Int, progress: Float): Float {
        val a = from.coerceIn(0, 100)
        return a + (score.coerceIn(0, 100) - a) * progress.coerceIn(0f, 1f)
    }

    /** Arc length for [value] when the whole arc ([fullSweep] degrees) means 100. */
    fun sweep(value: Float, fullSweep: Float): Float = fullSweep * value.coerceIn(0f, 100f) / 100f

    /** The number shown while the gauge moves: goes with the arc, ends exactly at the score. */
    fun shown(value: Float): Int = value.coerceIn(0f, 100f).roundToInt()
}

/**
 * docs/MOTION.md: with "Remove animations" (Android sets the animator duration scale to 0)
 * nothing loops and the gauge appears already full. Battery saver sets the same scale on
 * many phones, which is what we want too.
 */
object ReducedMotion {
    fun isOn(animatorDurationScale: Float): Boolean = animatorDurationScale == 0f
}
