package io.github.dipro20debnath.nirapotta.ui.theme

import androidx.compose.ui.graphics.Color
import io.github.dipro20debnath.nirapotta.score.ScoreBand

// Tokens from the plan's design system. Day 2 moves them into design-tokens.json
// and generates this file and the Windows ResourceDictionary from it.
internal object Light {
    val Primary = Color(0xFF0F766E)
    val Secondary = Color(0xFF1E3A5F)
    val Background = Color(0xFFF8FAFC)
    val Surface = Color(0xFFFFFFFF)
    val Text = Color(0xFF0F172A)
}

internal object Dark {
    val Primary = Color(0xFF5EEAD4)
    val Secondary = Color(0xFF93C5FD)
    val Background = Color(0xFF0B1220)
    val Surface = Color(0xFF131C2E)
    val Text = Color(0xFFE2E8F0)
}

fun ScoreBand.color(dark: Boolean): Color = when (this) {
    ScoreBand.Excellent -> if (dark) Color(0xFF4ADE80) else Color(0xFF15803D)
    ScoreBand.Good -> if (dark) Color(0xFF67E8F9) else Color(0xFF0E7490)
    ScoreBand.NeedsAttention -> if (dark) Color(0xFFFBBF24) else Color(0xFFB45309)
    ScoreBand.HighRisk -> if (dark) Color(0xFFFB923C) else Color(0xFFC2410C)
    ScoreBand.Critical -> if (dark) Color(0xFFF87171) else Color(0xFFB91C1C)
}
