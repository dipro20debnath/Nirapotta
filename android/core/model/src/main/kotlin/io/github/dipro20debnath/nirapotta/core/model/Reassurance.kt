package io.github.dipro20debnath.nirapotta.core.model

import kotlin.math.hypot

/**
 * How the "all is well" tick is drawn (decision 048), with the same numbers as Windows
 * (Nirapotta.Core.Reassurance). When it may be shown is decided from the findings: Assessment.reassuring.
 */
object Reassurance {
    data class Point(val x: Float, val y: Float)

    /**
     * @property badge size of the round badge, 0.6 to 1.
     * @property mark how much of the mark is drawn, 0 to 1.
     * @property halo size of the single soft ring, 1 to 1.5.
     * @property haloAlpha its opacity; 0 before it starts and when it is over.
     */
    data class Frame(val badge: Float, val mark: Float, val halo: Float, val haloAlpha: Float)

    /** The mark's three corners, as parts of the badge's width and height. */
    val corners = listOf(Point(0.28f, 0.52f), Point(0.44f, 0.67f), Point(0.73f, 0.36f))

    /** The badge grows, the mark is drawn, one ring spreads and fades. At 1 it stands still. */
    fun at(progress: Float): Frame {
        val p = progress.coerceIn(0f, 1f)
        fun part(from: Float, to: Float) = ((p - from) / (to - from)).coerceIn(0f, 1f)
        val halo = part(0.5f, 1f)
        return Frame(0.6f + 0.4f * part(0f, 0.4f), part(0.3f, 0.8f), 1 + 0.5f * halo, if (halo > 0f && halo < 1f) 0.35f * (1 - halo) else 0f)
    }

    /** The part of the mark drawn so far, as points to join with lines. */
    fun markPoints(drawn: Float): List<Point> {
        val (a, b, c) = corners
        fun length(p: Point, q: Point) = hypot(q.x - p.x, q.y - p.y)
        fun between(p: Point, q: Point, t: Float) = Point(p.x + (q.x - p.x) * t, p.y + (q.y - p.y) * t)
        val first = length(a, b)
        val second = length(b, c)
        val at = drawn.coerceIn(0f, 1f) * (first + second)
        return when {
            at <= 0f -> emptyList()
            at <= first -> listOf(a, between(a, b, at / first))
            else -> listOf(a, b, between(b, c, (at - first) / second))
        }
    }
}
