package io.github.dipro20debnath.nirapotta.core.designsystem

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.LinearOutSlowInEasing
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.compose.currentStateAsState
import io.github.dipro20debnath.nirapotta.core.model.Reassurance

/**
 * Decision 048: turns round the shield while a scan is really running, and is removed with it.
 * Fades in, so a scan of a fraction of a second does not flash. The caller shows something still
 * instead when [rememberReducedMotion] is true.
 */
@Composable
fun RadarSweep(modifier: Modifier = Modifier, color: Color = MaterialTheme.colorScheme.primary) {
    val lifecycle by LocalLifecycleOwner.current.lifecycle.currentStateAsState()
    if (rememberReducedMotion() || !lifecycle.isAtLeast(Lifecycle.State.RESUMED)) return
    val appear = remember { Animatable(0f) }
    LaunchedEffect(Unit) { appear.animateTo(1f, tween(Motion.mediumMs)) }
    val turn = rememberInfiniteTransition(label = "radar").animateFloat(0f, 360f, infiniteRepeatable(tween(Motion.radarMs, easing = LinearEasing)), label = "radar")
    // Both values are read in the layer: each frame turns the finished drawing and recomposes nothing.
    Canvas(modifier.graphicsLayer { rotationZ = turn.value; alpha = appear.value }) {
        val radius = size.minDimension / 2 - 1.dp.toPx()
        for (part in listOf(1f, 0.72f)) drawCircle(color, radius * part, alpha = 0.25f, style = Stroke(1.dp.toPx()))
        // The tail covers the last 100 of 360 degrees, behind the leading edge.
        drawCircle(Brush.sweepGradient(0f to color.copy(alpha = 0f), 260f / 360 to color.copy(alpha = 0f), 1f to color.copy(alpha = 0.32f)), radius)
        drawLine(color, center, Offset(center.x + radius, center.y), strokeWidth = 2.dp.toPx(), cap = StrokeCap.Round, alpha = 0.8f)
    }
}

/**
 * The badge with a tick that draws itself once, [afterMs] after it appears (the gauge fills
 * first). Show it only for Assessment.reassuring; the band word says the same in text.
 */
@Composable
fun TickBadge(color: Color, modifier: Modifier = Modifier, afterMs: Int = 0) {
    val reduced = rememberReducedMotion()
    val progress = remember { Animatable(if (reduced) 1f else 0f) }
    LaunchedEffect(reduced) {
        if (reduced) progress.snapTo(1f) else progress.animateTo(1f, tween(Motion.tickMs, delayMillis = afterMs, easing = LinearEasing))
    }
    // The band colours are checked against the surface colour for contrast (design-tokens.json).
    val mark = MaterialTheme.colorScheme.surface
    Canvas(modifier) {
        if (progress.value == 0f) return@Canvas
        val f = Reassurance.at(progress.value)
        val radius = size.minDimension / 2
        if (f.haloAlpha > 0f) drawCircle(color, radius * f.halo, alpha = f.haloAlpha)
        drawCircle(color, radius * f.badge)
        val points = Reassurance.markPoints(f.mark)
        if (points.isEmpty()) return@Canvas
        val line = Path().apply { points.forEachIndexed { i, p -> if (i == 0) moveTo(p.x * size.width, p.y * size.height) else lineTo(p.x * size.width, p.y * size.height) } }
        drawPath(line, mark, style = Stroke(size.minDimension * 0.09f, cap = StrokeCap.Round, join = StrokeJoin.Round))
    }
}

/** A card or step arrives: fades in and slides up a little, [order] short steps after the first. */
@Composable
fun Modifier.reveal(order: Int = 0): Modifier {
    if (rememberReducedMotion()) return this
    val shown = remember { Animatable(0f) }
    LaunchedEffect(Unit) { shown.animateTo(1f, tween(Motion.mediumMs, delayMillis = order * Motion.staggerMs, easing = LinearOutSlowInEasing)) }
    return graphicsLayer { alpha = shown.value; translationY = (1 - shown.value) * 16.dp.toPx() }
}
