package io.github.dipro20debnath.nirapotta.ui.theme

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable

private val LightScheme = lightColorScheme(
    primary = Light.Primary,
    secondary = Light.Secondary,
    background = Light.Background,
    surface = Light.Surface,
    onBackground = Light.Text,
    onSurface = Light.Text,
)

private val DarkScheme = darkColorScheme(
    primary = Dark.Primary,
    secondary = Dark.Secondary,
    background = Dark.Background,
    surface = Dark.Surface,
    onBackground = Dark.Text,
    onSurface = Dark.Text,
)

// No dynamic color: the shield, gauge and score colors must look the same on
// every phone and match the Windows app.
@Composable
fun NirapottaTheme(dark: Boolean = isSystemInDarkTheme(), content: @Composable () -> Unit) {
    MaterialTheme(colorScheme = if (dark) DarkScheme else LightScheme, content = content)
}
