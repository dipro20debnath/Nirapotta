package io.github.dipro20debnath.nirapotta.core.model

import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.hypot
import kotlin.math.sin

/** What a badge says; the words beside it say the same. */
enum class Sign {
    /** A tick: something is really done or really fine. */
    Fine,

    /** A lens: looked, and nothing known was found. Not a tick, because that is not proof (decision 051). */
    NothingFound,

    /** An exclamation mark. */
    Caution,

    /** A cross. */
    Danger,
}

/**
 * The signs' lines, in parts of the badge's width and height, and how much of them is drawn so
 * far. The numbers are the same as on Windows (Nirapotta.Core.Signs).
 */
object Signs {
    data class Point(val x: Float, val y: Float)

    private const val LENS_CORNERS = 24

    // Round, from where the handle joins it.
    private val lens = (0..LENS_CORNERS).map { PI / 4 + 2 * PI * it / LENS_CORNERS }
        .map { Point((0.445 + 0.16 * cos(it)).toFloat(), (0.445 + 0.16 * sin(it)).toFloat()) }

    /** The lines of a sign, in the order a pen would draw them. */
    fun lines(sign: Sign): List<List<Point>> = when (sign) {
        Sign.Fine -> listOf(listOf(Point(0.28f, 0.52f), Point(0.44f, 0.67f), Point(0.73f, 0.36f)))
        Sign.Caution -> listOf(listOf(Point(0.5f, 0.25f), Point(0.5f, 0.56f)), listOf(Point(0.5f, 0.74f), Point(0.5f, 0.745f)))
        Sign.Danger -> listOf(listOf(Point(0.34f, 0.34f), Point(0.66f, 0.66f)), listOf(Point(0.66f, 0.34f), Point(0.34f, 0.66f)))
        Sign.NothingFound -> listOf(lens, listOf(Point(0.558f, 0.558f), Point(0.72f, 0.72f)))
    }

    /** The part of the sign a pen has drawn at [drawn] (0 to 1), as lines to join. */
    fun drawn(sign: Sign, drawn: Float): List<List<Point>> {
        val lines = lines(sign)
        var left = drawn.coerceIn(0f, 1f) * lines.sumOf { length(it).toDouble() }.toFloat()
        val done = mutableListOf<List<Point>>()
        for (line in lines) {
            if (left <= 0f) break
            val length = length(line)
            // The last line is taken whole, so that rounding cannot leave it a hair short.
            done += if (left >= length - 1e-5f) line else start(line, left)
            left -= length
        }
        return done
    }

    private fun distance(p: Point, q: Point) = hypot(q.x - p.x, q.y - p.y)

    private fun length(line: List<Point>) = line.zipWithNext(::distance).sum()

    private fun start(line: List<Point>, length: Float): List<Point> {
        val part = mutableListOf(line.first())
        var left = length
        for ((p, q) in line.zipWithNext()) {
            val step = distance(p, q)
            if (left <= step) {
                val t = left / step
                part += Point(p.x + (q.x - p.x) * t, p.y + (q.y - p.y) * t)
                break
            }
            part += q
            left -= step
        }
        return part
    }
}
