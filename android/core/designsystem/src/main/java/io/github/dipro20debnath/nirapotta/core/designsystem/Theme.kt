package io.github.dipro20debnath.nirapotta.core.designsystem

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.staticCompositionLocalOf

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
)

/** True while the dark palette is in use; read by [bandColor]. */
val LocalDarkTheme = staticCompositionLocalOf { false }

// No dynamic color: the shield, gauge and score colors must look the same on
// every phone and match the Windows app.
@Composable
fun NirapottaTheme(dark: Boolean = isSystemInDarkTheme(), content: @Composable () -> Unit) {
    CompositionLocalProvider(LocalDarkTheme provides dark) {
        MaterialTheme(colorScheme = if (dark) DarkScheme else LightScheme, content = content)
    }
}
