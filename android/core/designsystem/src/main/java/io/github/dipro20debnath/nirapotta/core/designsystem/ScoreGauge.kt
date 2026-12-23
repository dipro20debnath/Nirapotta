package io.github.dipro20debnath.nirapotta.core.designsystem

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.key
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import io.github.dipro20debnath.nirapotta.core.model.Gauge
import io.github.dipro20debnath.nirapotta.core.model.Sign

/**
 * The home screen's score: a 270° arc that goes from the score shown before to the new one in
 * [Motion.gaugeMs], and the number with it, around the breathing shield. Colour comes with the band word outside the
 * gauge, never alone. With reduced motion it appears already there (docs/MOTION.md).
 *
 * @param from the score shown before (decision 051); 0 for the first one.
 * @param tick the "all is well" tick in the arc's gap, once the arc has arrived: only when the scan earned it.
 * @param isNew false when this same result was already shown: the tick then only stands there.
 * @param description the whole thing for TalkBack, e.g. "নিরাপত্তা স্কোর ৮৭, ভালো".
 */
@Composable
fun ScoreGauge(score: Int, color: Color, description: String, modifier: Modifier = Modifier, from: Int = 0, tick: Boolean = false, isNew: Boolean = true) {
    val reduced = rememberReducedMotion()
    val progress = remember(from, score) { Animatable(if (reduced) 1f else 0f) }
    LaunchedEffect(from, score, reduced) {
        if (reduced) progress.snapTo(1f) else progress.animateTo(1f, tween(Motion.gaugeMs, easing = Motion.gaugeEasing))
    }
    val track = MaterialTheme.colorScheme.outlineVariant

    Box(modifier.clearAndSetSemantics { contentDescription = description }, contentAlignment = Alignment.Center) {
        Canvas(Modifier.fillMaxSize()) {
            val stroke = size.minDimension * 0.07f
            val inset = stroke / 2
            val arcSize = Size(size.minDimension - stroke, size.minDimension - stroke)
            val topLeft = Offset((size.width - arcSize.width) / 2, inset)
            val start = Motion.gaugeStartDeg.toFloat()
            val full = Motion.gaugeSweepDeg.toFloat()
            drawArc(track, start, full, useCenter = false, topLeft = topLeft, size = arcSize, style = Stroke(stroke, cap = StrokeCap.Round))
            val sweep = Gauge.sweep(Gauge.value(from, score, progress.value), full)
            if (sweep > 0f) {
                drawArc(color, start, sweep, useCenter = false, topLeft = topLeft, size = arcSize, style = Stroke(stroke, cap = StrokeCap.Round))
            }
        }
        Shield(description = null, modifier = Modifier.fillMaxSize(0.56f), tint = color, breathe = true)
        Text(
            text = Gauge.shown(Gauge.value(from, score, progress.value)).toString(),
            style = MaterialTheme.typography.displayMedium,
            fontWeight = FontWeight.Bold,
            color = color,
            textAlign = TextAlign.Center,
            modifier = Modifier.fillMaxWidth(),
        )
        if (tick) {
            key(from, score) {
                SignBadge(Sign.Fine, color, Modifier.align(Alignment.BottomCenter).fillMaxSize(0.18f), afterMs = if (from == score) 0 else Motion.gaugeMs, moving = isNew)
            }
        }
    }
}
