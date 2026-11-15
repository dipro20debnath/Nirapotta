package io.github.dipro20debnath.nirapotta.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.tooling.preview.Preview
import androidx.compose.ui.unit.dp
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.ui.theme.NirapottaTheme

@Composable
fun HomeScreen() {
    Surface(color = MaterialTheme.colorScheme.background, modifier = Modifier.fillMaxSize()) {
        Column(
            modifier = Modifier
                .safeDrawingPadding()
                .verticalScroll(rememberScrollState())
                .padding(24.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(20.dp),
        ) {
            Text(stringResource(R.string.home_title), style = MaterialTheme.typography.headlineSmall)
            Shield(Modifier.size(140.dp))
            Card(Modifier.fillMaxWidth()) {
                Column(Modifier.padding(20.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text(stringResource(R.string.home_not_scanned), style = MaterialTheme.typography.titleMedium)
                    Text(stringResource(R.string.home_not_scanned_body), style = MaterialTheme.typography.bodyMedium)
                }
            }
            // Enabled on Day 4, when the app inventory scan exists.
            Button(onClick = {}, enabled = false, modifier = Modifier.fillMaxWidth()) {
                Text(stringResource(R.string.home_scan_button))
            }
            Text(
                stringResource(R.string.home_scan_soon),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            Spacer(Modifier.height(8.dp))
            Text(
                stringResource(R.string.home_privacy),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
}

/** Static shield for now; Day 15 adds the "breathing" animation and the score gauge. */
@Composable
private fun Shield(modifier: Modifier = Modifier) {
    val primary = MaterialTheme.colorScheme.primary
    val label = stringResource(R.string.home_not_scanned)
    Canvas(modifier.semantics { contentDescription = label }) {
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
        drawPath(outline, primary.copy(alpha = 0.12f))
        drawPath(outline, primary, style = Stroke(width = w * 0.05f, join = StrokeJoin.Round))
    }
}

@Preview(showBackground = true)
@Composable
private fun HomePreview() {
    NirapottaTheme { HomeScreen() }
}
