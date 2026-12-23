package io.github.dipro20debnath.nirapotta.ui

import io.github.dipro20debnath.nirapotta.core.model.Sign
import io.github.dipro20debnath.nirapotta.core.designsystem.reveal
import androidx.compose.runtime.key
import androidx.compose.foundation.layout.Box
import android.content.ClipData
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.provider.Settings
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.material3.AlertDialog
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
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
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.selection.toggleable
import androidx.compose.material3.Button
import androidx.compose.material3.OutlinedCard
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
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.ClipEntry
import androidx.compose.ui.platform.LocalClipboard
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.unit.dp
import androidx.core.net.toUri
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.core.designsystem.Spacing
import io.github.dipro20debnath.nirapotta.core.designsystem.color
import io.github.dipro20debnath.nirapotta.core.model.Capability
import io.github.dipro20debnath.nirapotta.core.model.CapabilityGrant
import io.github.dipro20debnath.nirapotta.core.model.InstallSource
import io.github.dipro20debnath.nirapotta.core.model.InstalledApp
import io.github.dipro20debnath.nirapotta.core.model.IocMatch
import io.github.dipro20debnath.nirapotta.core.model.MfsMatch
import io.github.dipro20debnath.nirapotta.core.model.MfsMatchKind
import io.github.dipro20debnath.nirapotta.core.model.ScoreBand
import io.github.dipro20debnath.nirapotta.core.scanner.CertificateDigest
import kotlinx.coroutines.launch
import java.text.DateFormat
import java.util.Date

/** Most worrying sources first: the user should see sideloaded apps without scrolling. */
private val SOURCE_ORDER = listOf(
    InstallSource.Sideloaded, InstallSource.Unknown, InstallSource.OtherStore, InstallSource.PlayStore, InstallSource.PreInstalled,
)

/** 0 = most worrying. Fake MFS apps and stalkerware, then outside-Play apps holding powerful abilities, then the rest. */
private fun concern(app: InstalledApp, match: IocMatch?, mfs: MfsMatch? = null): Int {
    val outside = app.listSource == InstallSource.Sideloaded || app.listSource == InstallSource.Unknown
    val powerful = app.capabilityConcern
    return when {
        mfs != null -> 0
        match?.isStalkerware == true -> 0
        match != null -> 1
        outside && powerful -> 2
        outside -> 3
        powerful -> 4
        else -> 5 + SOURCE_ORDER.indexOf(app.listSource)
    }
}

/**
 * @param removal what the last "Uninstall" ended with, shown until dismissed.
 * @param onUninstallReturned called when Android's uninstall confirmation closes; true when the app is gone.
 */
@Composable
fun InventoryScreen(
    state: InventoryState,
    onScan: () -> Unit,
    onBack: () -> Unit,
    initialSelection: String? = null,
    removal: Removal? = null,
    onUninstallReturned: (packageName: String, label: String) -> Boolean = { _, _ -> false },
    onDismissRemoval: () -> Unit = {},
) {
    var selected by rememberSaveable { mutableStateOf(initialSelection) }
    LaunchedEffect(Unit) { if (state == InventoryState.Idle) onScan() }

    // Android shows its own "Do you want to uninstall this app?"; Nirapotta cannot remove an app by itself.
    var uninstalling by rememberSaveable { mutableStateOf<List<String>?>(null) }
    val uninstall = rememberLauncherForActivityResult(ActivityResultContracts.StartActivityForResult()) {
        uninstalling?.let { (pkg, label) -> if (onUninstallReturned(pkg, label)) selected = null }
        uninstalling = null
    }
    val startUninstall: (InstalledApp) -> Unit = { app ->
        uninstalling = listOf(app.packageName, app.label)
        uninstall.launch(Intent(Intent.ACTION_DELETE, Uri.fromParts("package", app.packageName, null)))
    }

    val done = state as? InventoryState.Done
    val selectedApp = done?.apps?.firstOrNull { it.packageName == selected }
    BackHandler { if (selectedApp != null) selected = null else onBack() }

    Surface(color = MaterialTheme.colorScheme.background, modifier = Modifier.fillMaxSize()) {
        Column(Modifier.safeDrawingPadding().padding(horizontal = Spacing.l)) {
            TextButton(onClick = { if (selectedApp != null) selected = null else onBack() }) {
                Mark("‹ ", spoken = null)
                Text(stringResource(if (selectedApp != null) R.string.inv_title else R.string.inv_back_home))
            }
            if (removal != null) key(removal) { RemovalNote(removal, onDismissRemoval) }
            when {
                done == null -> Scanning()
                selectedApp != null -> key(selectedApp.packageName) {
                    Box(Modifier.reveal(sideways = true)) {
                        AppDetail(selectedApp, done.iocMatches[selectedApp.packageName], done.mfsMatches[selectedApp.packageName], onUninstall = startUninstall)
                    }
                }
                else -> AppList(done, onSelect = { selected = it.packageName }, onRescan = onScan)
            }
        }
    }
}

@Composable
private fun RemovalNote(removal: Removal, onDismiss: () -> Unit) {
    val (mark, spoken, color) = if (removal.removed) {
        Triple(Sign.Fine, stringResource(R.string.mark_no_concern), ScoreBand.Excellent.color())
    } else {
        Triple(Sign.Caution, stringResource(R.string.band_needs_attention), ScoreBand.NeedsAttention.color())
    }
    OutlinedCard(Modifier.reveal().fillMaxWidth().padding(bottom = Spacing.s)) {
        Column(Modifier.padding(Spacing.l)) {
            // Said once by TalkBack when it appears, like the score on the home screen.
            Row(Modifier.semantics(mergeDescendants = true) { liveRegion = LiveRegionMode.Polite }, horizontalArrangement = Arrangement.spacedBy(Spacing.s)) {
                DrawnMark(mark, spoken, color)
                Text(
                    stringResource(if (removal.removed) R.string.uninstall_done else R.string.uninstall_not_done, removal.label),
                    style = MaterialTheme.typography.bodyLarge,
                )
            }
            TextButton(onClick = onDismiss) { Text(stringResource(R.string.live_dismiss)) }
        }
    }
}

/**
 * "Uninstall" (decision 041): opens Android's own confirmation; nothing is removed without it.
 * Apps that came with the phone cannot be uninstalled, only turned off in their settings. For
 * stalkerware Nirapotta first says what removing it can mean for the user's safety.
 */
@Composable
private fun UninstallSection(app: InstalledApp, flagged: Boolean, stalkerware: Boolean, onUninstall: () -> Unit) {
    var warn by rememberSaveable { mutableStateOf(false) }
    Column(verticalArrangement = Arrangement.spacedBy(Spacing.xs)) {
        if (app.cameWithPhone) {
            Text(stringResource(R.string.uninstall_preinstalled), style = MaterialTheme.typography.bodyMedium)
        } else {
            val go = { if (stalkerware) warn = true else onUninstall() }
            if (flagged) {
                Button(onClick = go, modifier = Modifier.fillMaxWidth()) { Text(stringResource(R.string.uninstall_button, app.label)) }
            } else {
                OutlinedButton(onClick = go, modifier = Modifier.fillMaxWidth()) { Text(stringResource(R.string.uninstall_button, app.label)) }
            }
            if (Capability.DeviceAdmin in app.grantedCapabilities) {
                Text(stringResource(R.string.uninstall_device_admin), style = MaterialTheme.typography.bodySmall)
            }
            Text(stringResource(R.string.uninstall_hint), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
    }
    if (warn) {
        AlertDialog(
            onDismissRequest = { warn = false },
            title = { Text(stringResource(R.string.uninstall_stalker_title)) },
            text = { Text(stringResource(R.string.uninstall_stalker_body)) },
            confirmButton = { TextButton(onClick = { warn = false; onUninstall() }) { Text(stringResource(R.string.uninstall_stalker_go)) } },
            dismissButton = { TextButton(onClick = { warn = false }) { Text(stringResource(R.string.uninstall_cancel)) } },
        )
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
    var onlyPowerful by rememberSaveable { mutableStateOf(false) }
    val counts = done.apps.groupingBy { it.listSource }.eachCount()
    val powerfulCount = done.apps.count { it.capabilityConcern }
    val stalkerCount = done.iocMatches.values.count { it.isStalkerware }
    val visible = done.apps
        .filter { showSystem || !it.cameWithPhone || done.iocMatches.containsKey(it.packageName) || done.mfsMatches.containsKey(it.packageName) }
        .filter { !onlyPowerful || it.grantedCapabilities.isNotEmpty() || done.iocMatches.containsKey(it.packageName) || done.mfsMatches.containsKey(it.packageName) }
        .sortedWith(compareBy({ concern(it, done.iocMatches[it.packageName], done.mfsMatches[it.packageName]) }, { it.label.lowercase() }))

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
                    // Day 23: counts, not buttons (a chip that does nothing was announced as one).
                    if (n > 0) CountPill("${sourceName(source)}: $n")
                }
            }
            if (stalkerCount > 0) {
                Note("✕", stringResource(R.string.band_critical), pluralStringResource(R.plurals.inv_stalker_note, stalkerCount, stalkerCount), ScoreBand.Critical.color())
            }
            val sideloaded = counts[InstallSource.Sideloaded] ?: 0
            if (sideloaded > 0) {
                Note("!", stringResource(R.string.band_needs_attention), pluralStringResource(R.plurals.inv_sideloaded_note, sideloaded, sideloaded), ScoreBand.NeedsAttention.color())
            }
            if (powerfulCount > 0) {
                Note("!", stringResource(R.string.band_needs_attention), pluralStringResource(R.plurals.inv_capable_note, powerfulCount, powerfulCount), ScoreBand.NeedsAttention.color())
            }
            Toggle(stringResource(R.string.cap_only_filter), onlyPowerful) { onlyPowerful = it }
            Toggle(stringResource(R.string.inv_show_system), showSystem) { showSystem = it }
            HorizontalDivider()
        }
        items(visible, key = { it.packageName }) { app ->
            AppRow(app, done.iocMatches[app.packageName], done.mfsMatches[app.packageName], onClick = { onSelect(app) })
        }
        item {
            OutlinedButton(onClick = onRescan, modifier = Modifier.fillMaxWidth().padding(top = Spacing.l)) {
                Text(stringResource(R.string.inv_rescan))
            }
            Text(
                stringResource(R.string.ioc_attribution),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.padding(vertical = Spacing.l),
            )
        }
    }
}

@Composable
private fun Note(mark: String, spoken: String, text: String, color: Color) {
    Row(Modifier.padding(bottom = Spacing.s).semantics(mergeDescendants = true) {}) {
        Mark(mark, spoken, Modifier.widthIn(min = Spacing.l).padding(end = Spacing.xs), color, MaterialTheme.typography.bodyMedium)
        Text(text, color = color, style = MaterialTheme.typography.bodyMedium)
    }
}

@Composable
private fun CountPill(text: String) {
    Surface(shape = MaterialTheme.shapes.small, border = BorderStroke(1.dp, MaterialTheme.colorScheme.outline)) {
        Text(text, style = MaterialTheme.typography.labelLarge, modifier = Modifier.padding(horizontal = Spacing.m, vertical = Spacing.s))
    }
}

@Composable
private fun Toggle(label: String, checked: Boolean, onChange: (Boolean) -> Unit) {
    // Day 23: the whole row is the switch, so TalkBack says what it switches ("Show system
    // apps, switch, off") instead of only "switch, off", and the label is tappable too.
    Row(
        verticalAlignment = Alignment.CenterVertically,
        modifier = Modifier.fillMaxWidth().toggleable(value = checked, role = Role.Switch, onValueChange = onChange),
    ) {
        Text(label, modifier = Modifier.weight(1f))
        Switch(checked = checked, onCheckedChange = null)
    }
}

@Composable
private fun AppRow(app: InstalledApp, match: IocMatch?, mfs: MfsMatch?, onClick: () -> Unit) {
    val level = concern(app, match, mfs)
    val (mark, color) = when {
        level <= 1 -> "✕" to ScoreBand.Critical.color()
        level <= 4 -> "!" to ScoreBand.NeedsAttention.color()
        else -> "✓" to ScoreBand.Excellent.color()
    }
    val spoken = stringResource(
        when {
            level <= 1 -> R.string.band_critical
            level <= 4 -> R.string.band_needs_attention
            else -> R.string.mark_no_concern
        },
    )
    Row(Modifier.fillMaxWidth().clickable(onClick = onClick).padding(vertical = Spacing.s), verticalAlignment = Alignment.CenterVertically) {
        Mark(mark, spoken, Modifier.widthIn(min = Spacing.xl).padding(end = Spacing.xs), color, MaterialTheme.typography.titleMedium)
        Column(Modifier.weight(1f)) {
            Text(app.label, style = MaterialTheme.typography.titleMedium)
            Text(sourceLine(app), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
            val tags = buildList {
                if (mfs != null) add(stringResource(R.string.tag_fake_mfs, mfs.reference.name))
                if (match != null) add(stringResource(R.string.tag_stalkerware))
                app.grantedCapabilities.sortedBy { it.ordinal }.forEach { add(capabilityName(it)) }
            }
            if (tags.isNotEmpty()) {
                // Abilities of firmware apps are listed, but not in the warning colour.
                val worrying = mfs != null || match != null || app.capabilityConcern
                Text(tags.joinToString(" · "), style = MaterialTheme.typography.bodySmall, color = if (worrying) color else MaterialTheme.colorScheme.onSurfaceVariant)
            }
        }
        Mark("›", spoken = null, style = MaterialTheme.typography.titleMedium)
    }
}

@Composable
private fun AppDetail(app: InstalledApp, match: IocMatch?, mfs: MfsMatch? = null, onUninstall: (InstalledApp) -> Unit = {}) {
    val context = LocalContext.current
    val clipboard = LocalClipboard.current
    val scope = rememberCoroutineScope()
    val date = remember { DateFormat.getDateTimeInstance(DateFormat.MEDIUM, DateFormat.SHORT) }

    Column(Modifier.verticalScroll(rememberScrollState()).padding(bottom = Spacing.xl), verticalArrangement = Arrangement.spacedBy(Spacing.m)) {
        Text(app.label, style = MaterialTheme.typography.headlineSmall, modifier = Modifier.semantics { heading() })
        SelectionContainer { Text(app.packageName, style = MaterialTheme.typography.bodyMedium, fontFamily = FontFamily.Monospace) }

        if (mfs != null) FakeMfsCard(mfs)
        if (match != null) StalkerwareCard(match)
        UninstallSection(app, flagged = mfs != null || match != null || app.capabilityConcern, stalkerware = match?.isStalkerware == true) { onUninstall(app) }

        Fact(stringResource(R.string.inv_source), sourceLine(app))
        Fact(stringResource(R.string.inv_version), "${app.versionName ?: "?"} (${app.versionCode})")
        Fact(stringResource(R.string.inv_installed), date.format(Date(app.firstInstallMillis)))
        Fact(stringResource(R.string.inv_updated), date.format(Date(app.lastUpdateMillis)))

        Text(stringResource(R.string.cap_section), style = MaterialTheme.typography.titleMedium, modifier = Modifier.semantics { heading() })
        if (app.capabilities.isEmpty()) {
            Text(stringResource(R.string.cap_none), style = MaterialTheme.typography.bodyMedium)
        }
        if (app.capabilityConcern && app.source == InstallSource.PlayStore) {
            // Many everyday Play apps need these (caller ID, smartwatch, verification codes).
            Text(stringResource(R.string.cap_play_context), style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
        for (grant in app.capabilities.sortedWith(compareBy({ !it.granted }, { it.capability.ordinal }))) {
            CapabilityCard(app, grant)
        }

        Text(stringResource(R.string.inv_signer), style = MaterialTheme.typography.titleMedium, modifier = Modifier.semantics { heading() })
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
private fun FakeMfsCard(m: MfsMatch) {
    val context = LocalContext.current
    OutlinedCard(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(Spacing.l), verticalArrangement = Arrangement.spacedBy(Spacing.s)) {
            MarkedTitle("✕", stringResource(R.string.band_critical), stringResource(R.string.mfs_title, m.reference.name), ScoreBand.Critical.color())
            Text(
                stringResource(if (m.kind == MfsMatchKind.Repackaged) R.string.mfs_repackaged_body else R.string.mfs_impersonation_body, m.reference.name),
                style = MaterialTheme.typography.bodyMedium,
            )
            m.reference.packageName?.let { official ->
                Button(onClick = {
                    context.startActivity(Intent(Intent.ACTION_VIEW, "market://details?id=$official".toUri()).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
                }, modifier = Modifier.fillMaxWidth()) { Text(stringResource(R.string.mfs_open_official, m.reference.name)) }
            }
        }
    }
}

@Composable
private fun StalkerwareCard(match: IocMatch) {
    val color = if (match.isStalkerware) ScoreBand.Critical.color() else ScoreBand.NeedsAttention.color()
    OutlinedCard(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(Spacing.l), verticalArrangement = Arrangement.spacedBy(Spacing.s)) {
            MarkedTitle(
                if (match.isStalkerware) "✕" else "!",
                stringResource(if (match.isStalkerware) R.string.band_critical else R.string.band_needs_attention),
                stringResource(R.string.ioc_title),
                color,
            )
            Text(
                stringResource(if (match.isStalkerware) R.string.ioc_stalker_body else R.string.ioc_watchware_body, match.entry.name),
                style = MaterialTheme.typography.bodyMedium,
            )
            Text(
                stringResource(if (match.byCertificate) R.string.ioc_by_cert else R.string.ioc_by_package),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
}

@Composable
private fun CapabilityCard(app: InstalledApp, grant: CapabilityGrant) {
    val context = LocalContext.current
    val color = if (grant.granted) ScoreBand.NeedsAttention.color() else MaterialTheme.colorScheme.onSurfaceVariant
    Column(verticalArrangement = Arrangement.spacedBy(Spacing.xs)) {
        Row(Modifier.semantics(mergeDescendants = true) {}) {
            Mark(if (grant.granted) "! " else "· ", if (grant.granted) stringResource(R.string.band_needs_attention) else null, color = color, style = MaterialTheme.typography.bodyLarge)
            Text(capabilityName(grant.capability), color = color, style = MaterialTheme.typography.bodyLarge)
        }
        Text(stringResource(capabilityWhy(grant.capability)), style = MaterialTheme.typography.bodyMedium)
        if (!grant.granted) {
            Text(stringResource(R.string.cap_requested_only), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
        TextButton(onClick = { context.startActivity(capabilitySettings(grant.capability, app.packageName)) }) {
            Text(stringResource(R.string.cap_open_settings))
        }
    }
}

private fun capabilitySettings(cap: Capability, pkg: String): Intent = when (cap) {
    Capability.Accessibility -> Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS)
    Capability.DeviceAdmin -> Intent(Settings.ACTION_SECURITY_SETTINGS)
    Capability.NotificationListener -> Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)
    Capability.Overlay -> Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.fromParts("package", pkg, null))
    Capability.Sms -> Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", pkg, null))
}.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)

@Composable
private fun capabilityName(cap: Capability): String = stringResource(
    when (cap) {
        Capability.Accessibility -> R.string.cap_accessibility
        Capability.DeviceAdmin -> R.string.cap_device_admin
        Capability.NotificationListener -> R.string.cap_notification
        Capability.Overlay -> R.string.cap_overlay
        Capability.Sms -> R.string.cap_sms
    },
)

private fun capabilityWhy(cap: Capability): Int = when (cap) {
    Capability.Accessibility -> R.string.cap_accessibility_why
    Capability.DeviceAdmin -> R.string.cap_device_admin_why
    Capability.NotificationListener -> R.string.cap_notification_why
    Capability.Overlay -> R.string.cap_overlay_why
    Capability.Sms -> R.string.cap_sms_why
}

/** A card's title after a sign; TalkBack reads "Critical risk, Possible fake bKash" and can jump to it as a heading. */
@Composable
private fun MarkedTitle(sign: String, spoken: String, title: String, color: Color) {
    Row(Modifier.semantics(mergeDescendants = true) { heading() }) {
        Mark("$sign ", spoken, color = color, style = MaterialTheme.typography.titleMedium)
        Text(title, color = color, style = MaterialTheme.typography.titleMedium)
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
    val base = when {
        app.cameWithPhone && app.source == InstallSource.PlayStore -> stringResource(R.string.src_preinstalled_updated)
        app.cameWithPhone -> sourceName(InstallSource.PreInstalled)
        app.source == InstallSource.OtherStore -> InstallSource.KNOWN_STORES[app.installer] ?: sourceName(app.source)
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
