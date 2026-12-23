package io.github.dipro20debnath.nirapotta.core.model

/**
 * How a badge moves while its sign is drawn (decision 048; the sign itself: [Signs]), with the
 * same numbers as Windows (Nirapotta.Core.Reassurance). When the "all is well" tick may be
 * shown is decided from the findings: Assessment.reassuring.
 */
object Reassurance {
    /**
     * @property badge size of the round badge, 0.6 to 1.
     * @property mark how much of the mark is drawn, 0 to 1.
     * @property halo size of the single soft ring, 1 to 1.5.
     * @property haloAlpha its opacity; 0 before it starts and when it is over.
     */
    data class Frame(val badge: Float, val mark: Float, val halo: Float, val haloAlpha: Float)

    /** The badge grows, the mark is drawn, one ring spreads and fades. At 1 it stands still. */
    fun at(progress: Float): Frame {
        val p = progress.coerceIn(0f, 1f)
        fun part(from: Float, to: Float) = ((p - from) / (to - from)).coerceIn(0f, 1f)
        val halo = part(0.5f, 1f)
        return Frame(0.6f + 0.4f * part(0f, 0.4f), part(0.3f, 0.8f), 1 + 0.5f * halo, if (halo > 0f && halo < 1f) 0.35f * (1 - halo) else 0f)
    }
}
