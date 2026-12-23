// Generated from design/design-tokens.json by tools/design_tokens.py. Do not edit by hand.
package io.github.dipro20debnath.nirapotta.core.designsystem

import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

object LightTokens {
    val primary = Color(0xFF0F766E)
    val onPrimary = Color(0xFFFFFFFF)
    val secondary = Color(0xFF1E3A5F)
    val background = Color(0xFFF8FAFC)
    val surface = Color(0xFFFFFFFF)
    val text = Color(0xFF0F172A)
    val textMuted = Color(0xFF475569)
    val outline = Color(0xFFCBD5E1)
    val bandExcellent = Color(0xFF15803D)
    val bandGood = Color(0xFF0E7490)
    val bandNeedsAttention = Color(0xFFB45309)
    val bandHighRisk = Color(0xFFC2410C)
    val bandCritical = Color(0xFFB91C1C)
}

object DarkTokens {
    val primary = Color(0xFF5EEAD4)
    val onPrimary = Color(0xFF0B1220)
    val secondary = Color(0xFF93C5FD)
    val background = Color(0xFF0B1220)
    val surface = Color(0xFF131C2E)
    val text = Color(0xFFE2E8F0)
    val textMuted = Color(0xFF94A3B8)
    val outline = Color(0xFF334155)
    val bandExcellent = Color(0xFF4ADE80)
    val bandGood = Color(0xFF67E8F9)
    val bandNeedsAttention = Color(0xFFFBBF24)
    val bandHighRisk = Color(0xFFFB923C)
    val bandCritical = Color(0xFFF87171)
}

object Spacing {
    val xs = 4.dp
    val s = 8.dp
    val m = 12.dp
    val l = 16.dp
    val xl = 24.dp
}

object Radius {
    val card = 12.dp
    val sheet = 20.dp
}

object Motion {
    const val fastMs: Int = 150
    const val mediumMs: Int = 300
    const val gaugeMs: Int = 800
    const val breathMs: Int = 4000
    const val breathScale: Float = 1.03f
    const val radarMs: Int = 2400
    const val tickMs: Int = 700
    const val pulseMs: Int = 1200
    const val staggerMs: Int = 40
    const val drawMs: Int = 1100
    const val boxMs: Int = 1300
    const val lookMs: Int = 1200
    val gaugeEasing = androidx.compose.animation.core.CubicBezierEasing(0.2f, 0.0f, 0.0f, 1.0f)
    const val gaugeStartDeg: Int = 135
    const val gaugeSweepDeg: Int = 270
}

object TypeScale {
    val display = 36.sp
    val title = 24.sp
    val subtitle = 18.sp
    val body = 16.sp
    val caption = 14.sp
    const val banglaLineHeight: Float = 1.5f
}
