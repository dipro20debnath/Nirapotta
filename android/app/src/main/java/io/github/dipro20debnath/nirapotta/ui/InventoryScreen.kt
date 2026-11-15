package io.github.dipro20debnath.nirapotta.ui

import android.content.ClipData
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.provider.Settings
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AssistChip
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.ClipEntry
import androidx.compose.ui.platform.LocalClipboard
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontFamily
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.core.designsystem.Spacing
import io.github.dipro20debnath.nirapotta.core.designsystem.color
import io.github.dipro20debnath.nirapotta.core.model.InstallSource
import io.github.dipro20debnath.nirapotta.core.model.InstalledApp
import io.github.dipro20debnath.nirapotta.core.model.ScoreBand
import io.github.dipro20debnath.nirapotta.core.scanner.CertificateDigest
import kotlinx.coroutines.launch
import java.text.DateFormat
import java.util.Date

/** Most worrying sources first: the user should see sideloaded apps without scrolling. */
private val SOURCE_ORDER = listOf(
    InstallSource.Sideloaded, InstallSource.Unknown, InstallSource.OtherStore, InstallSource.PlayStore, InstallSource.PreInstalled,
)

@Composable
fun InventoryScreen(state: InventoryState, onScan: () -> Unit, onBack: () -> Unit) {
    var selected by rememberSaveable { mutableStateOf<String?>(null) }
    LaunchedEffect(Unit) { if (state == InventoryState.Idle) onScan() }

    val done = state as? InventoryState.Done
    val selectedApp = done?.apps?.firstOrNull { it.packageName == selected }
    BackHandler { if (selectedApp != null) selected = null else onBack() }

    Surface(color = MaterialTheme.colorScheme.background, modifier = Modifier.fillMaxSize()) {
        Column(Modifier.safeDrawingPadding().padding(horizontal = Spacing.l)) {
            TextButton(onClick = { if (selectedApp != null) selected = null else onBack() }) {
                Text("‹ " + stringResource(if (selectedApp != null) R.string.inv_title else R.string.inv_back_home))
            }
            when {
                done == null -> Scanning()
                selectedApp != null -> AppDetail(selectedApp)
                else -> AppList(done, onSelect = { selected = it.packageName }, onRescan = onScan)
            }
        }
    }
}

@Composable
private fun Scanning() {
    Column(Modifier.fillMaxWidth().padding(top = Spacing.xl), horizontalAlignment = Alignment.CenterHorizontally) {
        CircularProgressIndicator()
        Spacer(Modifier.padding(Spacing.s))
        Text(stringResource(R.string.inv_scanning), style = MaterialTheme.typography.bodyLarge)
    }
}

@Composable
private fun AppList(done: InventoryState.Done, onSelect: (InstalledApp) -> Unit, onRescan: () -> Unit) {
    var showSystem by rememberSaveable { mutableStateOf(false) }
    val counts = done.apps.groupingBy { it.source }.eachCount()
    val visible = done.apps
        .filter { showSystem || it.source != InstallSource.PreInstalled }
        .sortedWith(compareBy({ SOURCE_ORDER.indexOf(it.source) }, { it.label.lowercase() }))

    LazyColumn(verticalArrangement = Arrangement.spacedBy(Spacing.xs)) {
        item {
            Text(stringResource(R.string.inv_title), style = MaterialTheme.typography.headlineSmall, modifier = Modifier.semantics { heading() })
            Text(
                pluralStringResource(R.plurals.inv_total, done.apps.size, done.apps.size),
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            FlowRow(horizontalArrangement = Arrangement.spacedBy(Spacing.s), modifier = Modifier.padding(vertical = Spacing.s)) {
                for (source in SOURCE_ORDER) {
                    val n = counts[source] ?: 0
                    if (n > 0) AssistChip(onClick = {}, label = { Text("${sourceName(source)}: $n") })
                }
            }
            val sideloaded = counts[InstallSource.Sideloaded] ?: 0
            if (sideloaded > 0) {
                Text(
                    "! " + pluralStringResource(R.plurals.inv_sideloaded_note, sideloaded, sideloaded),
                    style = MaterialTheme.typography.bodyMedium,
                    color = ScoreBand.NeedsAttention.color(),
                    modifier = Modifier.padding(bottom = Spacing.s),
                )
            }
            Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                Text(stringResource(R.string.inv_show_system), modifier = Modifier.weight(1f))
                Switch(checked = showSystem, onCheckedChange = { showSystem = it })
            }
            HorizontalDivider()
        }
        items(visible, key = { it.packageName }) { app -> AppRow(app, onClick = { onSelect(app) }) }
        item {
            OutlinedButton(onClick = onRescan, modifier = Modifier.fillMaxWidth().padding(vertical = Spacing.l)) {
                Text(stringResource(R.string.inv_rescan))
            }
        }
    }
}

@Composable
private fun AppRow(app: InstalledApp, onClick: () -> Unit) {
    val warn = app.source == InstallSource.Sideloaded || app.source == InstallSource.Unknown
    Row(Modifier.fillMaxWidth().clickable(onClick = onClick).padding(vertical = Spacing.s), verticalAlignment = Alignment.CenterVertically) {
        Text(
            if (warn) "!" else "✓",
            color = if (warn) ScoreBand.NeedsAttention.color() else ScoreBand.Excellent.color(),
            style = MaterialTheme.typography.titleMedium,
            modifier = Modifier.width(Spacing.xl),
        )
        Column(Modifier.weight(1f)) {
            Text(app.label, style = MaterialTheme.typography.titleMedium)
            Text(sourceLine(app), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
        Text("›", style = MaterialTheme.typography.titleMedium)
    }
}

@Composable
private fun AppDetail(app: InstalledApp) {
    val context = LocalContext.current
    val clipboard = LocalClipboard.current
    val scope = rememberCoroutineScope()
    val date = remember { DateFormat.getDateTimeInstance(DateFormat.MEDIUM, DateFormat.SHORT) }

    Column(Modifier.verticalScroll(rememberScrollState()).padding(bottom = Spacing.xl), verticalArrangement = Arrangement.spacedBy(Spacing.m)) {
        Text(app.label, style = MaterialTheme.typography.headlineSmall, modifier = Modifier.semantics { heading() })
        SelectionContainer { Text(app.packageName, style = MaterialTheme.typography.bodyMedium, fontFamily = FontFamily.Monospace) }
        Fact(stringResource(R.string.inv_source), sourceLine(app))
        Fact(stringResource(R.string.inv_version), "${app.versionName ?: "?"} (${app.versionCode})")
        Fact(stringResource(R.string.inv_installed), date.format(Date(app.firstInstallMillis)))
        Fact(stringResource(R.string.inv_updated), date.format(Date(app.lastUpdateMillis)))

        Text(stringResource(R.string.inv_signer), style = MaterialTheme.typography.titleMedium)
        Text(stringResource(R.string.inv_signer_hint), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
        if (app.signerSha256.isEmpty()) {
            Text(stringResource(R.string.inv_signer_none))
        }
        for (hex in app.signerSha256) {
            SelectionContainer {
                Text(CertificateDigest.colonSeparated(hex), fontFamily = FontFamily.Monospace, style = MaterialTheme.typography.bodySmall)
            }
            TextButton(onClick = {
                scope.launch { clipboard.setClipEntry(ClipEntry(ClipData.newPlainText("SHA-256", "${app.packageName} $hex"))) }
            }) { Text(stringResource(R.string.inv_copy)) }
        }

        OutlinedButton(onClick = {
            context.startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", app.packageName, null)))
        }, modifier = Modifier.fillMaxWidth()) { Text(stringResource(R.string.inv_open_settings)) }
    }
}

@Composable
private fun Fact(label: String, value: String) {
    Column {
        Text(label, style = MaterialTheme.typography.labelMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
        Text(value, style = MaterialTheme.typography.bodyLarge)
    }
}

@Composable
private fun sourceName(source: InstallSource): String = stringResource(
    when (source) {
        InstallSource.PlayStore -> R.string.src_play
        InstallSource.OtherStore -> R.string.src_other_store
        InstallSource.PreInstalled -> R.string.src_preinstalled
        InstallSource.Sideloaded -> R.string.src_sideloaded
        InstallSource.Unknown -> R.string.src_unknown
    },
)

/** "Play Store-এর বাইরে · Chrome থেকে" — names the app that started the install when Android tells us. */
@Composable
private fun sourceLine(app: InstalledApp): String {
    val pm = LocalContext.current.packageManager
    val base = when (app.source) {
        InstallSource.OtherStore -> InstallSource.KNOWN_STORES[app.installer] ?: sourceName(app.source)
        else -> sourceName(app.source)
    }
    val viaPackage = when {
        app.source != InstallSource.Sideloaded -> null
        app.initiator != null -> app.initiator
        app.installer != null && app.installer !in InstallSource.PACKAGE_INSTALLERS -> app.installer
        else -> null
    }
    val via = viaPackage?.let { appLabel(pm, it) }
    return if (via != null) "$base · " + stringResource(R.string.inv_via, via) else base
}

private fun appLabel(pm: PackageManager, packageName: String): String = runCatching {
    val info = if (android.os.Build.VERSION.SDK_INT >= android.os.Build.VERSION_CODES.TIRAMISU) {
        pm.getApplicationInfo(packageName, PackageManager.ApplicationInfoFlags.of(0))
    } else {
        @Suppress("DEPRECATION")
        pm.getApplicationInfo(packageName, 0)
    }
    pm.getApplicationLabel(info).toString()
}.getOrDefault(packageName)
