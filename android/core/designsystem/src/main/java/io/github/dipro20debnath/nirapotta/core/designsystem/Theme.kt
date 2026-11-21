package io.github.dipro20debnath.nirapotta.core.designsystem

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.text.TextStyle

private val LightScheme = lightColorScheme(
    primary = LightTokens.primary,
    onPrimary = LightTokens.onPrimary,
    secondary = LightTokens.secondary,
    background = LightTokens.background,
    onBackground = LightTokens.text,
    surface = LightTokens.surface,
    onSurface = LightTokens.text,
    onSurfaceVariant = LightTokens.textMuted,
    outline = LightTokens.outline,
    // Dividers and the gauge track: the same token as Windows (OutlineBrush), not M3's default.
    outlineVariant = LightTokens.outline,
    // Day 23: cards, switches and sheets take their colour from these. Left unset, Material's
    // own lavender grey showed through and teal, orange and red text on cards fell below 4.5:1.
    surfaceVariant = LightTokens.surface,
    surfaceContainerLowest = LightTokens.surface,
    surfaceContainerLow = LightTokens.surface,
    surfaceContainer = LightTokens.surface,
    surfaceContainerHigh = LightTokens.surface,
    surfaceContainerHighest = LightTokens.surface,
    surfaceBright = LightTokens.surface,
    surfaceDim = LightTokens.background,
)

private val DarkScheme = darkColorScheme(
    primary = DarkTokens.primary,
    onPrimary = DarkTokens.onPrimary,
    secondary = DarkTokens.secondary,
    background = DarkTokens.background,
    onBackground = DarkTokens.text,
    surface = DarkTokens.surface,
    onSurface = DarkTokens.text,
    onSurfaceVariant = DarkTokens.textMuted,
    outline = DarkTokens.outline,
    outlineVariant = DarkTokens.outline,
    // Day 23: cards, switches and sheets take their colour from these. Left unset, Material's
    // own lavender grey showed through and teal, orange and red text on cards fell below 4.5:1.
    surfaceVariant = DarkTokens.surface,
    surfaceContainerLowest = DarkTokens.surface,
    surfaceContainerLow = DarkTokens.surface,
    surfaceContainer = DarkTokens.surface,
    surfaceContainerHigh = DarkTokens.surface,
    surfaceContainerHighest = DarkTokens.surface,
    surfaceBright = DarkTokens.surface,
    surfaceDim = DarkTokens.background,
)

/** True while the dark palette is in use; read by [bandColor]. */
val LocalDarkTheme = staticCompositionLocalOf { false }

// No dynamic color: the shield, gauge and score colors must look the same on
// every phone and match the Windows app.
/**
 * @param simpleMode "সহজ মোড": every text style 15% larger, on top of the system font size.
 */
@Composable
fun NirapottaTheme(
    dark: Boolean = isSystemInDarkTheme(),
    simpleMode: Boolean = false,
    content: @Composable () -> Unit,
) {
    val base = Typography()
    val typography = if (simpleMode) base.scaled(SIMPLE_MODE_SCALE) else base
    CompositionLocalProvider(LocalDarkTheme provides dark) {
        MaterialTheme(colorScheme = if (dark) DarkScheme else LightScheme, typography = typography, content = content)
    }
}

private const val SIMPLE_MODE_SCALE = 1.15f

private fun TextStyle.scaled(f: Float) = copy(fontSize = fontSize * f, lineHeight = lineHeight * f)

private fun Typography.scaled(f: Float) = Typography(
    displayLarge = displayLarge.scaled(f), displayMedium = displayMedium.scaled(f), displaySmall = displaySmall.scaled(f),
    headlineLarge = headlineLarge.scaled(f), headlineMedium = headlineMedium.scaled(f), headlineSmall = headlineSmall.scaled(f),
    titleLarge = titleLarge.scaled(f), titleMedium = titleMedium.scaled(f), titleSmall = titleSmall.scaled(f),
    bodyLarge = bodyLarge.scaled(f), bodyMedium = bodyMedium.scaled(f), bodySmall = bodySmall.scaled(f),
    labelLarge = labelLarge.scaled(f), labelMedium = labelMedium.scaled(f), labelSmall = labelSmall.scaled(f),
)
