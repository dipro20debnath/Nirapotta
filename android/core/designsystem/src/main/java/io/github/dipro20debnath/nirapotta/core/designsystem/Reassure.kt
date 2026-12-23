package io.github.dipro20debnath.nirapotta.core.designsystem

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.LinearOutSlowInEasing
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.animation.expandVertically
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.shrinkVertically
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
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.translate
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.compose.currentStateAsState
import io.github.dipro20debnath.nirapotta.core.model.Reassurance
import io.github.dipro20debnath.nirapotta.core.model.Sign
import io.github.dipro20debnath.nirapotta.core.model.Signs
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.sin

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
 * A round badge whose sign draws itself once, [afterMs] after it appears (for a score: once the
 * gauge has arrived). The tick for a score only for Assessment.reassuring; the words beside it say
 * the same as the sign.
 *
 * @param moving false when it only says how things already were.
 */
@Composable
fun SignBadge(sign: Sign, color: Color, modifier: Modifier = Modifier, afterMs: Int = 0, moving: Boolean = true) {
    val still = rememberReducedMotion() || !moving
    val progress = remember { Animatable(if (still) 1f else 0f) }
    LaunchedEffect(still) {
        if (still) progress.snapTo(1f) else progress.animateTo(1f, tween(Motion.tickMs, delayMillis = afterMs, easing = LinearEasing))
    }
    // The band colours are checked against the surface colour for contrast (design-tokens.json).
    val mark = MaterialTheme.colorScheme.surface
    Canvas(modifier) {
        if (progress.value == 0f) return@Canvas
        val f = Reassurance.at(progress.value)
        val radius = size.minDimension / 2
        // The ring is for good news only.
        if (f.haloAlpha > 0f && sign == Sign.Fine) drawCircle(color, radius * f.halo, alpha = f.haloAlpha)
        drawCircle(color, radius * f.badge)
        drawSign(sign, f.mark, mark)
    }
}

/**
 * The lens looks around while a check really runs (decision 051); the caller removes it with the
 * answer. It fades in after 150 ms, so a quick answer comes without it. Nothing with reduced motion.
 */
@Composable
fun LookingLens(modifier: Modifier = Modifier) {
    if (rememberReducedMotion()) return
    val color = MaterialTheme.colorScheme.primary
    val mark = MaterialTheme.colorScheme.onPrimary
    val appear = remember { Animatable(0f) }
    LaunchedEffect(Unit) { appear.animateTo(1f, tween(Motion.fastMs, delayMillis = Motion.fastMs)) }
    val turn = rememberInfiniteTransition(label = "lens").animateFloat(0f, 2 * PI.toFloat(), infiniteRepeatable(tween(Motion.lookMs, easing = LinearEasing)), label = "lens")
    Canvas(modifier.graphicsLayer { alpha = appear.value }) {
        drawCircle(color, size.minDimension / 2)
        translate(cos(turn.value) * size.minDimension * 0.07f, sin(turn.value) * size.minDimension * 0.07f) { drawSign(Sign.NothingFound, 1f, mark) }
    }
}

private fun DrawScope.drawSign(sign: Sign, drawn: Float, color: Color) {
    val lines = Signs.drawn(sign, drawn)
    if (lines.isEmpty()) return
    val path = Path()
    for (line in lines) line.forEachIndexed { i, p -> if (i == 0) path.moveTo(p.x * size.width, p.y * size.height) else path.lineTo(p.x * size.width, p.y * size.height) }
    drawPath(path, color, style = Stroke(size.minDimension * 0.09f, cap = StrokeCap.Round, join = StrokeJoin.Round))
}

/**
 * A card, step or screen arrives: fades in and slides a little, [order] short steps after the
 * first; from below, or with [sideways] from the side the reader is heading to.
 */
@Composable
fun Modifier.reveal(order: Int = 0, sideways: Boolean = false): Modifier {
    if (rememberReducedMotion()) return this
    val shown = remember { Animatable(0f) }
    LaunchedEffect(Unit) { shown.animateTo(1f, tween(Motion.mediumMs, delayMillis = order * Motion.staggerMs, easing = LinearOutSlowInEasing)) }
    return graphicsLayer {
        alpha = shown.value.coerceAtLeast(0.01f) // TalkBack leaves out what is fully transparent
        if (sideways) translationX = (1 - shown.value) * 24.dp.toPx() else translationY = (1 - shown.value) * 16.dp.toPx()
    }
}

/**
 * A bar's length (0 to 1): grows from nothing when it first appears, and later moves from the old
 * length to the new. To be read inside `graphicsLayer { }`, so a frame recomposes nothing.
 */
@Composable
fun growing(length: Float): () -> Float {
    if (rememberReducedMotion()) return { length }
    val grown = remember { Animatable(0f) }
    LaunchedEffect(length) { grown.animateTo(length, tween(Motion.gaugeMs, easing = Motion.gaugeEasing)) }
    return { grown.value }
}

/** What opens below its button, or closes again: what is under it moves aside instead of jumping. */
@Composable
fun Fold(open: Boolean, content: @Composable () -> Unit) {
    if (rememberReducedMotion()) {
        if (open) content()
        return
    }
    AnimatedVisibility(open, enter = fadeIn(tween(Motion.mediumMs)) + expandVertically(tween(Motion.mediumMs)), exit = fadeOut(tween(Motion.mediumMs)) + shrinkVertically(tween(Motion.mediumMs))) { content() }
}
