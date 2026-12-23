package io.github.dipro20debnath.nirapotta.ui

import io.github.dipro20debnath.nirapotta.core.designsystem.Fold
import android.text.format.DateUtils
import androidx.activity.compose.BackHandler
import androidx.annotation.StringRes
import androidx.compose.animation.core.LinearOutSlowInEasing
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedCard
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.compose.currentStateAsState
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.core.designsystem.Spacing
import io.github.dipro20debnath.nirapotta.core.designsystem.rememberReducedMotion
import io.github.dipro20debnath.nirapotta.core.model.Sensor
import io.github.dipro20debnath.nirapotta.core.model.SensorUse
import io.github.dipro20debnath.nirapotta.sensors.SensorText

/**
 * @property on the user's choice.
 * @property now what is in use now; null while the watch is not running.
 * @property recent finished uses, newest first.
 */
data class SensorWatchState(
    val on: Boolean = false,
    val now: List<SensorUse>? = null,
    val recent: List<SensorUse> = emptyList(),
    val hasUsageAccess: Boolean = false,
    val mayNotify: Boolean = true,
)

/** On the home screen: whether the watch is on, and what is in use this moment. */
@Composable
fun SensorCard(state: SensorWatchState, onOpen: () -> Unit) {
    val context = LocalContext.current
    val now = state.now.orEmpty()
    OutlinedCard(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(Spacing.l), verticalArrangement = Arrangement.spacedBy(Spacing.xs)) {
            Row(horizontalArrangement = Arrangement.spacedBy(Spacing.m), verticalAlignment = Alignment.CenterVertically) {
                SensorBadge(now.map { it.sensor }.toSet().ifEmpty { setOf(Sensor.Camera) }, active = now.isNotEmpty())
                Column(Modifier.weight(1f)) {
                    Text(stringResource(R.string.sensor_title), style = MaterialTheme.typography.titleMedium, modifier = Modifier.semantics { heading() })
                    Text(
                        when {
                            !state.on -> stringResource(R.string.sensor_home_off)
                            state.now == null -> stringResource(R.string.sensor_not_running)
                            now.isEmpty() -> stringResource(R.string.sensor_none_now)
                            else -> stringResource(R.string.sensor_now_using, SensorText.devices(context, now.map { it.sensor }))
                        },
                        style = MaterialTheme.typography.bodyMedium,
                    )
                }
            }
            TextButton(onClick = onOpen) { Text(stringResource(R.string.sensor_open)) }
        }
    }
}

/** Decision 044: the switch, who uses the camera and microphone now and in the last days, and "are they listening to us?". */
@Composable
fun SensorScreen(
    state: SensorWatchState,
    onBack: () -> Unit,
    onTurn: (Boolean) -> Unit,
    onOpenUsageAccess: () -> Unit,
    onOpenNotificationSettings: () -> Unit,
    onOpenPrivacySettings: () -> Unit,
    onClear: () -> Unit,
) {
    BackHandler(onBack = onBack)
    val context = LocalContext.current
    Surface(color = MaterialTheme.colorScheme.background, modifier = Modifier.fillMaxSize()) {
        Column(
            modifier = Modifier.safeDrawingPadding().verticalScroll(rememberScrollState()).padding(Spacing.xl),
            verticalArrangement = Arrangement.spacedBy(Spacing.l),
        ) {
            TextButton(onClick = onBack) {
                Mark("‹ ", spoken = null)
                Text(stringResource(R.string.inv_back_home))
            }
            Text(stringResource(R.string.sensor_title), style = MaterialTheme.typography.headlineSmall, modifier = Modifier.semantics { heading() })
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(Spacing.m),
                modifier = Modifier.fillMaxWidth().toggleable(value = state.on, role = Role.Switch, onValueChange = onTurn),
            ) {
                Text(stringResource(R.string.sensor_switch), style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
                Switch(checked = state.on, onCheckedChange = null)
            }
            Text(stringResource(R.string.sensor_switch_body), style = MaterialTheme.typography.bodyMedium)

            if (state.on && !state.mayNotify) {
                Text(stringResource(R.string.sensor_no_notifications), style = MaterialTheme.typography.bodyMedium)
                OutlinedButton(onClick = onOpenNotificationSettings, modifier = Modifier.fillMaxWidth()) { Text(stringResource(R.string.sensor_allow_notifications)) }
            }
            if (state.on) {
                if (state.hasUsageAccess) {
                    Text(stringResource(R.string.sensor_access_on), style = MaterialTheme.typography.bodyMedium)
                } else {
                    // Said in full before Settings opens, so the choice is an informed one.
                    OutlinedCard(Modifier.fillMaxWidth()) {
                        Column(Modifier.padding(Spacing.l), verticalArrangement = Arrangement.spacedBy(Spacing.s)) {
                            Text(stringResource(R.string.sensor_access_title), style = MaterialTheme.typography.titleMedium, modifier = Modifier.semantics { heading() })
                            Text(stringResource(R.string.sensor_access_body), style = MaterialTheme.typography.bodyMedium)
                            Button(onClick = onOpenUsageAccess) { Text(stringResource(R.string.sensor_access_open)) }
                        }
                    }
                }

                Heading(R.string.sensor_now)
                Column(Modifier.semantics { liveRegion = LiveRegionMode.Polite }, verticalArrangement = Arrangement.spacedBy(Spacing.s)) {
                    when {
                        state.now == null -> Text(stringResource(R.string.sensor_not_running), style = MaterialTheme.typography.bodyMedium)
                        state.now.isEmpty() -> Text(stringResource(R.string.sensor_none_now), style = MaterialTheme.typography.bodyMedium)
                        else -> state.now.forEach { Use(it, stringResource(R.string.sensor_since, SensorText.time(context, it.startMillis))) }
                    }
                }
            }

            if (state.on || state.recent.isNotEmpty()) {
                Heading(R.string.sensor_recent)
                if (state.recent.isEmpty()) Text(stringResource(R.string.sensor_none_recent), style = MaterialTheme.typography.bodyMedium)
                state.recent.take(SHOWN).forEach {
                    val day = DateUtils.formatDateTime(
                        context, it.startMillis,
                        DateUtils.FORMAT_SHOW_WEEKDAY or DateUtils.FORMAT_ABBREV_WEEKDAY or DateUtils.FORMAT_SHOW_DATE or DateUtils.FORMAT_ABBREV_MONTH or DateUtils.FORMAT_NO_YEAR or DateUtils.FORMAT_SHOW_TIME,
                    )
                    Use(it, "$day · ${stringResource(R.string.sensor_was_on_for, SensorText.duration(context, it.durationMillis ?: 0))}")
                }
                if (state.recent.size > SHOWN) Text(stringResource(R.string.sensor_older, state.recent.size - SHOWN), style = MaterialTheme.typography.bodySmall)
                if (state.recent.isNotEmpty()) TextButton(onClick = onClear) { Text(stringResource(R.string.sensor_clear)) }
            }

            Text(stringResource(R.string.sensor_privacy_body), style = MaterialTheme.typography.bodyMedium)
            OutlinedButton(onClick = onOpenPrivacySettings, modifier = Modifier.fillMaxWidth()) { Text(stringResource(R.string.sensor_privacy_settings)) }
            Text(stringResource(R.string.sensor_limits), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
            Listening()
        }
    }
}

private const val SHOWN = 50

@Composable
private fun Heading(@StringRes text: Int) =
    Text(stringResource(text), style = MaterialTheme.typography.titleMedium, modifier = Modifier.semantics { heading() })

@Composable
private fun Use(use: SensorUse, timing: String) {
    val context = LocalContext.current
    Row(
        Modifier.fillMaxWidth().semantics(mergeDescendants = true) {},
        horizontalArrangement = Arrangement.spacedBy(Spacing.m),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        SensorBadge(setOf(use.sensor), active = use.active)
        Column(Modifier.weight(1f)) {
            Text(SensorText.devices(context, listOf(use.sensor)), style = MaterialTheme.typography.titleSmall)
            Text(SensorText.who(context, use.guess), style = MaterialTheme.typography.bodyMedium)
            Text(timing, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
    }
}

/** "Do Facebook and Google listen to us?": the same words and sources as on Windows (decision 043). */
@Composable
private fun Listening() {
    var open by rememberSaveable { mutableStateOf(false) }
    OutlinedCard(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(Spacing.l), verticalArrangement = Arrangement.spacedBy(Spacing.s)) {
            Heading(R.string.myth_header)
            Text(stringResource(R.string.myth_short), style = MaterialTheme.typography.bodyMedium)
            Fold(open) {
                Column(verticalArrangement = Arrangement.spacedBy(Spacing.s)) {
                    for (part in intArrayOf(R.string.myth_research, R.string.myth_caution, R.string.myth_why, R.string.myth_do)) {
                        Text(stringResource(part), style = MaterialTheme.typography.bodyMedium)
                    }
                }
            }
            TextButton(onClick = { open = !open }) { Text(stringResource(if (open) R.string.myth_hide else R.string.myth_show)) }
        }
    }
}

/**
 * The round badge of the pop-up, here too. While in use, a ring leaves it every 1.6 s; only on a
 * resumed screen and never with animations turned off (docs/MOTION.md). The words beside it say the same.
 */
@Composable
private fun SensorBadge(sensors: Set<Sensor>, active: Boolean) {
    val fill = if (active) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.surfaceVariant
    val ink = if (active) MaterialTheme.colorScheme.onPrimary else MaterialTheme.colorScheme.onSurfaceVariant
    Box(Modifier.size(48.dp), contentAlignment = Alignment.Center) {
        val lifecycle by LocalLifecycleOwner.current.lifecycle.currentStateAsState()
        if (active && !rememberReducedMotion() && lifecycle.isAtLeast(Lifecycle.State.RESUMED)) {
            val ring = rememberInfiniteTransition(label = "ring").animateFloat(
                initialValue = 0f, targetValue = 1f, animationSpec = infiniteRepeatable(tween(1600, easing = LinearOutSlowInEasing)), label = "ring",
            )
            // Read while drawing: each frame redraws the ring and recomposes nothing.
            Canvas(Modifier.size(48.dp)) {
                drawCircle(fill, radius = (16 + 8 * ring.value).dp.toPx(), alpha = 0.6f * (1 - ring.value), style = Stroke(1.5.dp.toPx()))
            }
        }
        Row(
            Modifier.size(32.dp).background(fill, CircleShape).then(if (active) Modifier else Modifier.border(1.dp, MaterialTheme.colorScheme.outline, CircleShape)),
            horizontalArrangement = Arrangement.Center,
            verticalAlignment = Alignment.CenterVertically,
        ) {
            val size = if (sensors.size > 1) 13.dp else 18.dp
            if (Sensor.Camera in sensors) Icon(painterResource(R.drawable.ic_sensor_camera), contentDescription = null, tint = ink, modifier = Modifier.size(size))
            if (Sensor.Microphone in sensors) Icon(painterResource(R.drawable.ic_sensor_microphone), contentDescription = null, tint = ink, modifier = Modifier.size(size))
        }
    }
}
