package io.github.dipro20debnath.nirapotta.ui

import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.text.TextStyle

/**
 * A sign beside text (✓ ! ✕ ›). Day 23: TalkBack would read the sign's Unicode name
 * ("multiplication x"), so it says [spoken] instead (the risk in words), or nothing when the
 * words beside it already say it. The sign is never the only way the risk is shown.
 */
@Composable
fun Mark(sign: String, spoken: String?, modifier: Modifier = Modifier, color: Color = Color.Unspecified, style: TextStyle = TextStyle.Default) {
    Text(
        sign,
        color = color,
        style = style,
        modifier = modifier.clearAndSetSemantics { if (spoken != null) contentDescription = spoken },
    )
}
