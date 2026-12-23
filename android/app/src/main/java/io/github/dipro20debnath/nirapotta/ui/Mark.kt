package io.github.dipro20debnath.nirapotta.ui

import io.github.dipro20debnath.nirapotta.core.model.Sign
import io.github.dipro20debnath.nirapotta.core.designsystem.SignBadge
import androidx.compose.ui.unit.sp
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.foundation.layout.size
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

/**
 * The same as a round badge whose sign draws itself (decision 051): for what has just happened,
 * and only when it really has. As large as the text beside it, also at 200%.
 */
@Composable
fun DrawnMark(sign: Sign, spoken: String?, color: Color, modifier: Modifier = Modifier) {
    val size = with(LocalDensity.current) { 22.sp.toDp() }
    SignBadge(sign, color, modifier.size(size).clearAndSetSemantics { if (spoken != null) contentDescription = spoken })
}
