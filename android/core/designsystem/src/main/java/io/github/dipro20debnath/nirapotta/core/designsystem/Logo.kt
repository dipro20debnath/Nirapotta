package io.github.dipro20debnath.nirapotta.core.designsystem

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.drawscope.scale
import androidx.compose.ui.graphics.drawscope.translate
import androidx.compose.ui.graphics.drawscope.withTransform
import androidx.compose.ui.graphics.vector.PathParser
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics

/**
 * The Nirapotta logo, "the guarded lamp" (decision 049), as on the launcher: in its own colours in
 * every theme. The shield on the home screen is not the logo but part of the score.
 *
 * @param description read by TalkBack, normally the app's name.
 * @param comesTogether when it appears, the hands close round the lamp and then it lights, once
 *   ([Motion.drawMs]); with reduced motion it is simply there.
 */
@Composable
fun Logo(description: String, modifier: Modifier = Modifier, comesTogether: Boolean = false) {
    val reduced = rememberReducedMotion()
    val progress = remember { Animatable(if (comesTogether && !reduced) 0f else 1f) }
    LaunchedEffect(reduced) { if (reduced) progress.snapTo(1f) else progress.animateTo(1f, tween(Motion.drawMs, easing = FastOutSlowInEasing)) }
    val hand = remember { listOf(LogoPaths.PALM, LogoPaths.THUMB).map { PathParser().parsePathString(it).toPath() } }
    val flame = remember { PathParser().parsePathString(LogoPaths.FLAME).toPath() }
    Canvas(modifier.semantics { contentDescription = description }) {
        val side = size.minDimension
        val unit = side * 0.7f / (2 * LogoPaths.RADIUS)
        val closed = (progress.value / 0.6f).coerceAtMost(1f)
        val lit = ((progress.value - 0.55f) / 0.45f).coerceIn(0f, 1f)
        drawRoundRect(Color(LogoPaths.TILE_COLOR), cornerRadius = CornerRadius(side * LogoPaths.CORNER))
        withTransform({
            translate(center.x - 50 * unit, center.y - LogoPaths.CENTRE_Y * unit)
            scale(unit, unit, Offset.Zero)
        }) {
            for (mirror in listOf(1f, -1f)) {
                scale(mirror, 1f, Offset(50f, 50f)) {
                    translate(left = -9f * (1 - closed)) { hand.forEach { drawPath(it, Color(LogoPaths.HANDS_COLOR), alpha = closed) } }
                }
            }
            // Grows from its foot, as a wick catches.
            if (lit > 0f) scale(0.3f + 0.7f * lit, Offset(50f, 52f)) { drawPath(flame, Color(LogoPaths.FLAME_COLOR), alpha = lit) }
        }
    }
}
