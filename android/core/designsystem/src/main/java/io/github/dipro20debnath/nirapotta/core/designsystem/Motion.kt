package io.github.dipro20debnath.nirapotta.core.designsystem

import android.provider.Settings
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalContext
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.compose.currentStateAsState
import io.github.dipro20debnath.nirapotta.core.model.ReducedMotion

/**
 * True when the user asked for no animations (Settings → Accessibility → Remove animations,
 * developer options, or battery saver on many phones: all set the animator scale to 0).
 */
@Composable
fun rememberReducedMotion(): Boolean {
    val context = LocalContext.current
    // Read again every time the screen comes back, so turning "Remove animations" on in
    // Settings and returning takes effect without restarting the app.
    val lifecycle by LocalLifecycleOwner.current.lifecycle.currentStateAsState()
    return remember(lifecycle.isAtLeast(Lifecycle.State.RESUMED)) {
        ReducedMotion.isOn(Settings.Global.getFloat(context.contentResolver, Settings.Global.ANIMATOR_DURATION_SCALE, 1f))
    }
}

/**
 * The shield's slow "breath": 1.0 → [Motion.breathScale] and back over [Motion.breathMs].
 * Runs only while the screen is resumed and motion is allowed; otherwise a steady 1.0, so
 * nothing redraws in the background (docs/MOTION.md).
 *
 * Returns a function, to be read inside `graphicsLayer { }`: the value changes every frame,
 * and reading it there only redraws the layer instead of recomposing the shield each frame.
 */
@Composable
fun breathingScale(enabled: Boolean): () -> Float {
    val lifecycle by LocalLifecycleOwner.current.lifecycle.currentStateAsState()
    if (!enabled || rememberReducedMotion() || !lifecycle.isAtLeast(Lifecycle.State.RESUMED)) return { 1f }
    val transition = rememberInfiniteTransition(label = "breath")
    val scale = transition.animateFloat(
        initialValue = 1f,
        targetValue = Motion.breathScale,
        animationSpec = infiniteRepeatable(tween(Motion.breathMs / 2, easing = FastOutSlowInEasing), RepeatMode.Reverse),
        label = "breath",
    )
    return { scale.value }
}
