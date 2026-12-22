package io.github.dipro20debnath.nirapotta.core.designsystem

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathMeasure
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics

/**
 * The Nirapotta shield. Same outline as the Windows app (MainWindow.xaml) and
 * the launcher icon.
 *
 * @param description read by TalkBack, e.g. "নিরাপত্তা স্কোর ৮৭, ভালো"; null when a parent
 *   (the score gauge) already says it.
 * @param breathe the slow scale "breath" on the home screen (docs/MOTION.md).
 * @param drawItself its outline is drawn once when it appears (the welcome step, decision 048).
 */
@Composable
fun Shield(
    description: String?,
    modifier: Modifier = Modifier,
    tint: Color = MaterialTheme.colorScheme.primary,
    breathe: Boolean = false,
    drawItself: Boolean = false,
) {
    val reduced = rememberReducedMotion()
    val drawn = remember { Animatable(if (drawItself && !reduced) 0f else 1f) }
    LaunchedEffect(reduced) { if (reduced) drawn.snapTo(1f) else drawn.animateTo(1f, tween(Motion.drawMs)) }
    val scale = breathingScale(breathe)
    val semantics = if (description != null) Modifier.semantics { contentDescription = description } else Modifier
    Canvas(modifier.graphicsLayer { val s = scale(); scaleX = s; scaleY = s }.then(semantics)) {
        val w = size.width
        val h = size.height
        val outline = Path().apply {
            moveTo(w * 0.5f, h * 0.04f)
            lineTo(w * 0.93f, h * 0.18f)
            lineTo(w * 0.93f, h * 0.48f)
            cubicTo(w * 0.93f, h * 0.73f, w * 0.74f, h * 0.88f, w * 0.5f, h * 0.96f)
            cubicTo(w * 0.26f, h * 0.88f, w * 0.07f, h * 0.73f, w * 0.07f, h * 0.48f)
            lineTo(w * 0.07f, h * 0.18f)
            close()
        }
        drawPath(outline, tint.copy(alpha = 0.12f * drawn.value))
        val line = if (drawn.value >= 1f) outline else Path().also { part ->
            val measure = PathMeasure().apply { setPath(outline, forceClosed = false) }
            measure.getSegment(0f, measure.length * drawn.value, part, startWithMoveTo = true)
        }
        drawPath(line, tint, style = Stroke(width = w * 0.05f, join = StrokeJoin.Round))
    }
}
