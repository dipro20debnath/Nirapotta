package io.github.dipro20debnath.nirapotta.core.designsystem

import androidx.compose.runtime.Composable
import androidx.compose.runtime.ReadOnlyComposable
import androidx.compose.ui.graphics.Color
import io.github.dipro20debnath.nirapotta.core.model.ScoreBand

fun ScoreBand.color(dark: Boolean): Color = when (this) {
    ScoreBand.Excellent -> if (dark) DarkTokens.bandExcellent else LightTokens.bandExcellent
    ScoreBand.Good -> if (dark) DarkTokens.bandGood else LightTokens.bandGood
    ScoreBand.NeedsAttention -> if (dark) DarkTokens.bandNeedsAttention else LightTokens.bandNeedsAttention
    ScoreBand.HighRisk -> if (dark) DarkTokens.bandHighRisk else LightTokens.bandHighRisk
    ScoreBand.Critical -> if (dark) DarkTokens.bandCritical else LightTokens.bandCritical
}

/** The band's color in the current theme. */
@Composable
@ReadOnlyComposable
fun ScoreBand.color(): Color = color(LocalDarkTheme.current)
