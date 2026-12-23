package io.github.dipro20debnath.nirapotta.ui

import io.github.dipro20debnath.nirapotta.core.designsystem.growing
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.TransformOrigin
import androidx.compose.runtime.key
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.provider.Settings
import android.text.format.Formatter
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedCard
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.core.graphics.drawable.toBitmap
import androidx.core.net.toUri
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.compose.currentStateAsState
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.core.designsystem.Spacing
import io.github.dipro20debnath.nirapotta.core.model.DataPeriod
import io.github.dipro20debnath.nirapotta.core.model.DataUse
import io.github.dipro20debnath.nirapotta.data.DataReader
import io.github.dipro20debnath.nirapotta.data.DataRow
import io.github.dipro20debnath.nirapotta.sensors.AppUsage
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.withContext

/**
 * @property rows most data first; null while they are being read for the first time.
 * @property justNow by app number: used since the last look, while this screen was open.
 * @property failed Usage Access is given, but Android returned no count; it is asked again.
 */
data class DataState(
    val hasUsageAccess: Boolean = false,
    val period: DataPeriod = DataPeriod.Today,
    val rows: List<DataRow>? = null,
    val justNow: Map<Int, Long> = emptyMap(),
    val failed: Boolean = false,
)

/** Android refreshes its count for an app only now and then (decision 045); looking more often would cost battery for nothing. */
private const val LOOK_AGAIN_MILLIS = 16_000L
private const val ROWS = 30

/** Reads only while this screen is in front; nothing about data use runs in the background. */
@Composable
fun DataRoute(onBack: () -> Unit) {
    val context = LocalContext.current
    val reader = remember { DataReader(context) }
    var period by rememberSaveable { mutableStateOf(DataPeriod.Today) }
    var state by remember { mutableStateOf(DataState(hasUsageAccess = AppUsage(context).hasAccess())) }
    val lifecycle by LocalLifecycleOwner.current.lifecycle.currentStateAsState()
    val resumed = lifecycle.isAtLeast(Lifecycle.State.RESUMED)
    LaunchedEffect(period, resumed) {
        if (!resumed) return@LaunchedEffect
        state = DataState(AppUsage(context).hasAccess(), period, state.rows.takeIf { state.period == period })
        // "Just now" is only what is used while this screen is in front, so the first look is compared with nothing.
        var before: List<DataRow>? = null
        while (state.hasUsageAccess) {
            val rows = withContext(Dispatchers.IO) { reader.read(period)?.let(reader::rows) }
            // No count: Usage Access was taken away while the screen was open, or Android had an error of its own.
            state = if (rows == null) DataState(AppUsage(context).hasAccess(), period, failed = true) else {
                DataState(true, period, rows, before?.let { old -> DataUse.since(old.map { it.data }, rows.map { it.data }) }.orEmpty())
            }
            before = rows
            delay(LOOK_AGAIN_MILLIS)
        }
    }
    DataScreen(
        state = state,
        onBack = onBack,
        onPeriod = { period = it },
        onOpenUsageAccess = { openUsageAccess(context) },
        onOpenApp = { open(context, Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", it, null))) },
        onOpenDataSettings = { open(context, Intent(Settings.ACTION_DATA_USAGE_SETTINGS), Intent(Settings.ACTION_SETTINGS)) },
    )
}

/** Straight to Nirapotta's own switch where the phone allows it, else the list of apps. */
internal fun openUsageAccess(context: Context) = open(
    context,
    Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS, "package:${context.packageName}".toUri()),
    Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS),
    Intent(Settings.ACTION_SETTINGS),
)

@Composable
fun DataScreen(
    state: DataState,
    onBack: () -> Unit,
    onPeriod: (DataPeriod) -> Unit,
    onOpenUsageAccess: () -> Unit,
    onOpenApp: (String) -> Unit,
    onOpenDataSettings: () -> Unit,
) {
    BackHandler(onBack = onBack)
    val context = LocalContext.current
    fun size(bytes: Long) = Formatter.formatShortFileSize(context, bytes)
    Surface(color = MaterialTheme.colorScheme.background, modifier = Modifier.fillMaxSize()) {
        Column(
            modifier = Modifier.safeDrawingPadding().verticalScroll(rememberScrollState()).padding(Spacing.xl),
            verticalArrangement = Arrangement.spacedBy(Spacing.l),
        ) {
            TextButton(onClick = onBack) {
                Mark("‹ ", spoken = null)
                Text(stringResource(R.string.inv_back_home))
            }
            Text(stringResource(R.string.data_title), style = MaterialTheme.typography.headlineSmall, modifier = Modifier.semantics { heading() })
            if (!state.hasUsageAccess) {
                // Said in full before Settings opens, as for the camera and microphone watch.
                OutlinedCard(Modifier.fillMaxWidth()) {
                    Column(Modifier.padding(Spacing.l), verticalArrangement = Arrangement.spacedBy(Spacing.s)) {
                        Text(stringResource(R.string.data_access_title), style = MaterialTheme.typography.titleMedium, modifier = Modifier.semantics { heading() })
                        Text(stringResource(R.string.data_access_body), style = MaterialTheme.typography.bodyMedium)
                        Button(onClick = onOpenUsageAccess) { Text(stringResource(R.string.sensor_access_open)) }
                    }
                }
            } else {
                FlowRow(horizontalArrangement = Arrangement.spacedBy(Spacing.s)) {
                    for ((period, name) in listOf(DataPeriod.Today to R.string.data_today, DataPeriod.Week to R.string.data_week, DataPeriod.Month to R.string.data_month)) {
                        FilterChip(
                            selected = state.period == period,
                            onClick = { onPeriod(period) },
                            label = { Text(stringResource(name)) },
                            colors = FilterChipDefaults.filterChipColors(
                                selectedContainerColor = MaterialTheme.colorScheme.primary,
                                selectedLabelColor = MaterialTheme.colorScheme.onPrimary,
                            ),
                        )
                    }
                }
                val rows = state.rows
                when {
                    state.failed -> Text(stringResource(R.string.data_failed), style = MaterialTheme.typography.bodyMedium)
                    rows == null -> Text(stringResource(R.string.data_reading), style = MaterialTheme.typography.bodyMedium)
                    rows.isEmpty() -> Text(stringResource(R.string.data_none), style = MaterialTheme.typography.bodyMedium)
                    else -> {
                        Text(
                            stringResource(R.string.data_total, size(rows.sumOf { it.data.total }), size(rows.sumOf { it.data.mobile }), size(rows.sumOf { it.data.wifi })),
                            style = MaterialTheme.typography.titleMedium,
                        )
                        Text(stringResource(R.string.data_live), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
                        val most = rows.first().data.total
                        rows.take(ROWS).forEach { key(it.data.uid) { AppRow(it, most, state.justNow[it.data.uid], ::size, onOpenApp) } }
                        if (rows.size > ROWS) {
                            val rest = rows.drop(ROWS)
                            Text(stringResource(R.string.data_rest, rest.size, size(rest.sumOf { it.data.total })), style = MaterialTheme.typography.bodySmall)
                        }
                    }
                }
                Text(stringResource(R.string.data_tap), style = MaterialTheme.typography.bodyMedium)
            }
            OutlinedButton(onClick = onOpenDataSettings, modifier = Modifier.fillMaxWidth()) { Text(stringResource(R.string.data_settings)) }
            OutlinedCard(Modifier.fillMaxWidth()) {
                Column(Modifier.padding(Spacing.l), verticalArrangement = Arrangement.spacedBy(Spacing.s)) {
                    Text(stringResource(R.string.data_listen_title), style = MaterialTheme.typography.titleMedium, modifier = Modifier.semantics { heading() })
                    Text(stringResource(R.string.data_listen_body), style = MaterialTheme.typography.bodyMedium)
                }
            }
            Text(stringResource(R.string.data_limits), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
    }
}

@Composable
private fun AppRow(row: DataRow, most: Long, justNow: Long?, size: (Long) -> String, onOpenApp: (String) -> Unit) {
    val d = row.data
    val tap = row.packageName?.let { pkg -> Modifier.clickable(onClickLabel = stringResource(R.string.data_open_app)) { onOpenApp(pkg) } } ?: Modifier
    Row(
        Modifier.fillMaxWidth().then(tap).heightIn(min = 48.dp).semantics(mergeDescendants = true) {},
        horizontalArrangement = Arrangement.spacedBy(Spacing.m),
    ) {
        val icon = remember(row.packageName) { row.icon?.toBitmap(96, 96)?.asImageBitmap() }
        Box(Modifier.size(32.dp)) { if (icon != null) Image(icon, contentDescription = null, modifier = Modifier.fillMaxSize()) }
        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(Spacing.xs)) {
            Text(row.label, style = MaterialTheme.typography.titleSmall)
            Text(size(d.total), style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
            // Only a picture of the number above it, so not read aloud.
            Box(Modifier.fillMaxWidth().height(4.dp).clip(CircleShape).background(MaterialTheme.colorScheme.surfaceVariant)) {
                val length = growing((d.total.toFloat() / most).coerceIn(0.01f, 1f))
                Box(Modifier.fillMaxSize().graphicsLayer { scaleX = length(); transformOrigin = TransformOrigin(0f, 0.5f) }.background(MaterialTheme.colorScheme.primary))
            }
            Text(stringResource(R.string.data_networks, size(d.mobile), size(d.wifi)), style = MaterialTheme.typography.bodySmall)
            Text(
                stringResource(R.string.data_sent_background, size(d.sent), size(d.background)),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            if (justNow != null) {
                Text(stringResource(R.string.data_just_now, size(justNow)), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.primary)
            }
        }
    }
}
