package io.github.dipro20debnath.nirapotta.ui

import io.github.dipro20debnath.nirapotta.core.model.Sign
import io.github.dipro20debnath.nirapotta.core.designsystem.Motion
import kotlinx.coroutines.delay
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.runtime.remember
import androidx.compose.runtime.key
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.OutlinedCard
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.foundation.selection.toggleable
import androidx.compose.material3.Switch
import androidx.compose.ui.semantics.Role
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.core.net.toUri
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.tooling.preview.Preview
import androidx.compose.ui.unit.dp
import io.github.dipro20debnath.nirapotta.core.model.ChainStatus
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.core.designsystem.NirapottaTheme
import io.github.dipro20debnath.nirapotta.core.designsystem.RadarSweep
import io.github.dipro20debnath.nirapotta.core.designsystem.ScoreGauge
import io.github.dipro20debnath.nirapotta.core.designsystem.Shield
import io.github.dipro20debnath.nirapotta.core.designsystem.Spacing
import io.github.dipro20debnath.nirapotta.core.designsystem.color
import io.github.dipro20debnath.nirapotta.core.designsystem.rememberReducedMotion
import io.github.dipro20debnath.nirapotta.core.designsystem.reveal
import io.github.dipro20debnath.nirapotta.core.model.ScoreBand
import io.github.dipro20debnath.nirapotta.core.rules.Finding
import io.github.dipro20debnath.nirapotta.core.rules.ScoreChange
import io.github.dipro20debnath.nirapotta.core.rules.Severity

/** How many findings the home screen shows; the rest are one tap away in the app list. */
private const val HOME_FINDINGS = 3

/**
 * @param mayScan false when the user chose "না" on the consent step.
 * @param scan the last scan, or [InventoryState.Idle] before the first one.
 * @param shown what the gauge showed before.
 * @param onOpenData the list of internet data by app; null leaves its button out.
 * @param sensors the camera and microphone watch; null leaves its card out.
 */
@Composable
fun HomeScreen(
    mayScan: Boolean = true,
    scan: InventoryState = InventoryState.Idle,
    shown: ShownScore = remember { ShownScore() },
    notificationPrompt: @Composable () -> Unit = {},
    onReviewConsent: () -> Unit = {},
    onScan: () -> Unit = {},
    onOpenList: () -> Unit = {},
    onOpenApp: (String) -> Unit = {},
    log: ChainStatus? = null,
    onExportLog: () -> Unit = {},
    onCopyDiagnostics: () -> Unit = {},
    onCheckLink: () -> Unit = {},
    simpleMode: Boolean = false,
    onSimpleModeChange: (Boolean) -> Unit = {},
    change: ScoreChange? = null,
    onDismissChange: () -> Unit = {},
    sensors: SensorWatchState? = null,
    onOpenSensors: () -> Unit = {},
    onOpenData: (() -> Unit)? = null,
) {
    Surface(color = MaterialTheme.colorScheme.background, modifier = Modifier.fillMaxSize()) {
        Column(
            modifier = Modifier
                .safeDrawingPadding()
                .verticalScroll(rememberScrollState())
                .padding(Spacing.xl),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(Spacing.l),
        ) {
            Text(stringResource(R.string.home_title), style = MaterialTheme.typography.headlineSmall, modifier = Modifier.semantics { heading() })

            // Day 23: one element that stays put while its words change ("scanning", then "score 87,
            // good"), so TalkBack says the result when a scan ends, as Narrator does on Windows.
            val status = when (scan) {
                is InventoryState.Done -> stringResource(R.string.score_spoken, scan.assessment.score, stringResource(bandLabel(scan.assessment.band)))
                InventoryState.Scanning -> stringResource(R.string.inv_scanning)
                InventoryState.Idle -> stringResource(R.string.home_not_scanned)
            }
            val before = remember(scan) { shown.last }
            KeepShown(scan, before, shown)
            Box(Modifier.clearAndSetSemantics { contentDescription = status; liveRegion = LiveRegionMode.Polite }, contentAlignment = Alignment.Center) {
                when (scan) {
                    is InventoryState.Done -> ScoreGauge(
                        score = scan.assessment.score,
                        color = scan.assessment.band.color(),
                        description = status,
                        modifier = Modifier.size(200.dp),
                        from = before?.assessment?.score ?: 0,
                        tick = scan.assessment.reassuring,
                        isNew = scan !== before,
                    )
                    // Decision 048: as large as the gauge that takes its place, so nothing jumps when the scan ends.
                    InventoryState.Scanning -> {
                        RadarSweep(Modifier.size(200.dp))
                        Shield(description = null, modifier = Modifier.size(112.dp))
                    }
                    InventoryState.Idle -> Shield(description = null, modifier = Modifier.size(140.dp), breathe = true)
                }
            }
            if (change != null && scan is InventoryState.Done) key(change) { LiveChangeCard(change, onOpenApp, onDismissChange) }
            when (scan) {
                is InventoryState.Done -> Result(scan, onOpenList, onOpenApp)
                InventoryState.Scanning -> {
                    // The radar says "working"; with animations turned off, the plain indicator does.
                    if (rememberReducedMotion()) CircularProgressIndicator()
                    // Said by the status above; not read twice.
                    Text(stringResource(R.string.inv_scanning), modifier = Modifier.clearAndSetSemantics { })
                }
                InventoryState.Idle -> {
                    OutlinedCard(Modifier.fillMaxWidth()) {
                        Column(Modifier.padding(Spacing.xl), verticalArrangement = Arrangement.spacedBy(Spacing.s)) {
                            Text(stringResource(R.string.home_not_scanned), style = MaterialTheme.typography.titleMedium)
                            Text(stringResource(R.string.home_not_scanned_body), style = MaterialTheme.typography.bodyMedium)
                        }
                    }
                }
            }

            notificationPrompt()
            TipCard()

            if (!mayScan) {
                Text(stringResource(R.string.home_no_consent), style = MaterialTheme.typography.bodyMedium)
                TextButton(onClick = onReviewConsent) { Text(stringResource(R.string.home_review_consent)) }
            }
            if (scan != InventoryState.Scanning) {
                Button(onClick = onScan, enabled = mayScan, modifier = Modifier.fillMaxWidth()) {
                    Text(stringResource(if (scan is InventoryState.Done) R.string.inv_rescan else R.string.home_scan_button))
                }
            }
            OutlinedButton(onClick = onCheckLink, modifier = Modifier.fillMaxWidth()) {
                Text(stringResource(R.string.home_link_check))
            }
            // Decision 044. Needs the consent above: who uses the camera is read from the installed apps.
            if (sensors != null && mayScan) SensorCard(sensors, onOpenSensors)
            // Decision 045. The same consent: the names come from the installed apps.
            if (onOpenData != null && mayScan) {
                OutlinedButton(onClick = onOpenData, modifier = Modifier.fillMaxWidth()) { Text(stringResource(R.string.data_home)) }
            }
            // Day 22, simple mode: the score, the top problems, the scan, link check and the tip;
            // the technical parts (log export, diagnostics) wait until it is turned off.
            if (log != null && !simpleMode) LogCard(log, onExportLog)
            Text(
                stringResource(R.string.home_privacy),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            PrivacyPolicyLink()
            // Day 22: e-mail breaches on Have I Been Pwned's own site, in the browser. The app has no
            // internet permission and sends nothing; a password check would need one, so it is Windows only.
            val context = LocalContext.current
            TextButton(onClick = {
                try {
                    context.startActivity(android.content.Intent(android.content.Intent.ACTION_VIEW, "https://haveibeenpwned.com/".toUri()))
                } catch (_: android.content.ActivityNotFoundException) {
                }
            }) { Text(stringResource(R.string.home_email_breach)) }
            if (!simpleMode) TextButton(onClick = onCopyDiagnostics) { Text(stringResource(R.string.diag_copy)) }
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier.fillMaxWidth().toggleable(value = simpleMode, role = Role.Switch, onValueChange = onSimpleModeChange),
            ) {
                Column(Modifier.weight(1f)) {
                    Text(stringResource(R.string.simple_mode), style = MaterialTheme.typography.titleSmall)
                    Text(stringResource(R.string.simple_mode_body), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
                }
                Switch(checked = simpleMode, onCheckedChange = null)
            }
        }
    }
}

/**
 * Keeps what the gauge shows for the next time. When a scan the user asked for ends well (the same
 * condition as the tick), the phone gives one light tap as the tick is drawn; the phone's own
 * "touch feedback" setting turns it off.
 */
@Composable
private fun KeepShown(scan: InventoryState, before: InventoryState.Done?, shown: ShownScore) {
    val haptics = LocalHapticFeedback.current
    val reduced = rememberReducedMotion()
    LaunchedEffect(scan) {
        if (scan == InventoryState.Scanning) shown.asked = true
        if (scan !is InventoryState.Done) return@LaunchedEffect
        val asked = shown.asked
        shown.asked = false
        shown.last = scan
        if (asked && scan !== before && scan.assessment.reassuring) {
            val gauge = if (before?.assessment?.score == scan.assessment.score) 0 else Motion.gaugeMs
            if (!reduced) delay((gauge + Motion.tickMs / 2).toLong())
            haptics.performHapticFeedback(HapticFeedbackType.Confirm)
        }
    }
}

@Composable
private fun Result(done: InventoryState.Done, onOpenList: () -> Unit, onOpenApp: (String) -> Unit) {
    val a = done.assessment
    val band = a.band
    val label = stringResource(bandLabel(band))

    // Day 15: the gauge (above, in HomeScreen) fills while the number counts up; the band word
    // and icon stay below, so the score never depends on colour alone (docs/MOTION.md).
    // The gauge already says "score 87, good"; hide the band word and "out of 100" from
    // TalkBack so they are not read a second time without the number.
    Column(horizontalAlignment = Alignment.CenterHorizontally, modifier = Modifier.clearAndSetSemantics { }) {
        Text("${bandIcon(band)}  $label", style = MaterialTheme.typography.titleMedium, color = band.color())
        Text(stringResource(R.string.score_out_of), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
    }

    if (a.findings.isEmpty()) {
        Text(stringResource(R.string.score_no_findings), style = MaterialTheme.typography.bodyLarge)
    } else {
        Text(
            pluralStringResource(R.plurals.score_findings, a.findings.size, a.findings.size),
            style = MaterialTheme.typography.titleMedium,
            modifier = Modifier.fillMaxWidth().semantics { heading() },
        )
        val context = LocalContext.current
        a.findings.take(HOME_FINDINGS).forEachIndexed { i, f ->
            val flag = f.rule.match.device
            FindingCard(f, Modifier.reveal(i), onFix = if (f.app == null && DeviceFix.canFix(flag)) ({ DeviceFix.open(context, flag!!) }) else null) {
                f.app?.let { onOpenApp(it.packageName) }
            }
        }
    }
    Text(stringResource(R.string.home_live_note), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
    OutlinedButton(onClick = onOpenList, modifier = Modifier.fillMaxWidth()) {
        Text(pluralStringResource(R.plurals.score_open_list, done.apps.size, done.apps.size))
    }
}

/** Decision 041: why the score moved by itself (an app installed, updated or removed while the app was open or away). */
@Composable
private fun LiveChangeCard(change: ScoreChange, onOpenApp: (String) -> Unit, onDismiss: () -> Unit) {
    val band = ScoreBand.of(change.to)
    val (sign, spoken, color) = when {
        change.fell || change.newRisks.isNotEmpty() -> Triple(bandSign(band), stringResource(bandLabel(band)), band.color())
        else -> Triple(Sign.Fine, stringResource(R.string.mark_no_concern), ScoreBand.Excellent.color())
    }
    fun names(labels: List<String>) = labels.take(3).joinToString(", ") + if (labels.size > 3) " …" else ""
    OutlinedCard(Modifier.reveal().fillMaxWidth()) {
        Column(Modifier.padding(Spacing.l), verticalArrangement = Arrangement.spacedBy(Spacing.xs)) {
            // One polite announcement with all of it, like the score above.
            Column(Modifier.semantics(mergeDescendants = true) { liveRegion = LiveRegionMode.Polite }, verticalArrangement = Arrangement.spacedBy(Spacing.xs)) {
                Row(horizontalArrangement = Arrangement.spacedBy(Spacing.s)) {
                    DrawnMark(sign, spoken, color)
                    Text(
                        when {
                            change.to < change.from -> stringResource(R.string.live_fell, change.from, change.to)
                            change.to > change.from -> stringResource(R.string.live_rose, change.from, change.to)
                            else -> stringResource(R.string.live_same, change.to)
                        },
                        style = MaterialTheme.typography.titleMedium,
                        color = color,
                    )
                }
                if (change.installed.isNotEmpty()) Text(stringResource(R.string.live_installed, names(change.installed)), style = MaterialTheme.typography.bodyMedium)
                if (change.removed.isNotEmpty()) Text(stringResource(R.string.live_removed, names(change.removed)), style = MaterialTheme.typography.bodyMedium)
                if (change.newRisks.isNotEmpty()) {
                    Text(pluralStringResource(R.plurals.live_new_risks, change.newRisks.size, change.newRisks.size), style = MaterialTheme.typography.bodyMedium)
                }
            }
            Row {
                change.worstNewApp?.let { pkg -> TextButton(onClick = { onDismiss(); onOpenApp(pkg) }) { Text(stringResource(R.string.score_details)) } }
                TextButton(onClick = onDismiss) { Text(stringResource(R.string.live_dismiss)) }
            }
        }
    }
}

/** What happened → why it matters → what to do (docs/WIREFRAMES.md). */
@Composable
private fun FindingCard(f: Finding, modifier: Modifier = Modifier, onFix: (() -> Unit)? = null, onOpen: () -> Unit) {
    val lang = LocalConfiguration.current.locales[0].language
    val band = when (f.rule.level) {
        Severity.Critical -> ScoreBand.Critical
        Severity.High -> ScoreBand.HighRisk
        Severity.Medium -> ScoreBand.NeedsAttention
        Severity.Low -> ScoreBand.Good
    }
    OutlinedCard(modifier.fillMaxWidth()) {
        Row(Modifier.padding(Spacing.l)) {
            // Day 23: TalkBack says the risk ("High risk") for the sign, and can jump between findings by heading.
            Mark(bandIcon(band), stringResource(bandLabel(band)), Modifier.widthIn(min = Spacing.xl).padding(end = Spacing.xs), band.color(), MaterialTheme.typography.titleMedium)
            Column(verticalArrangement = Arrangement.spacedBy(Spacing.xs)) {
                Text(f.rule.title.get(lang), style = MaterialTheme.typography.titleMedium, color = band.color(), modifier = Modifier.semantics { heading() })
                Text(f.app?.label ?: stringResource(R.string.finding_this_phone), style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.SemiBold)
                Text(f.rule.why.get(lang), style = MaterialTheme.typography.bodyMedium)
                Text(f.rule.fix.get(lang), style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
                if (f.app != null) TextButton(onClick = onOpen) { Text(stringResource(R.string.score_details)) }
                // Day 20: straight to the Settings screen that fixes it; scan again afterwards.
                if (onFix != null) TextButton(onClick = onFix) { Text(stringResource(R.string.score_fix)) }
            }
        }
    }
}

private fun bandIcon(band: ScoreBand): String = when (band) {
    ScoreBand.Excellent, ScoreBand.Good -> "✓"
    ScoreBand.NeedsAttention, ScoreBand.HighRisk -> "!"
    ScoreBand.Critical -> "✕"
}

/** The same signs, drawn. A lower score never gets the tick, even in a good band: something changed for the worse. */
private fun bandSign(band: ScoreBand): Sign = if (band == ScoreBand.Critical) Sign.Danger else Sign.Caution

private fun bandLabel(band: ScoreBand): Int = when (band) {
    ScoreBand.Excellent -> R.string.band_excellent
    ScoreBand.Good -> R.string.band_good
    ScoreBand.NeedsAttention -> R.string.band_needs_attention
    ScoreBand.HighRisk -> R.string.band_high_risk
    ScoreBand.Critical -> R.string.band_critical
}

@Preview(showBackground = true)
@Composable
private fun HomePreview() {
    NirapottaTheme { HomeScreen() }
}

/** Day 12: the hash-chained log's own check, and export as JSON (docs/EVENT_LOG.md). */
@Composable
private fun LogCard(log: ChainStatus, onExport: () -> Unit) {
    OutlinedCard(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(Spacing.l), verticalArrangement = Arrangement.spacedBy(Spacing.xs)) {
            Text(stringResource(R.string.log_title), style = MaterialTheme.typography.titleSmall)
            if (log.ok) {
                Text(pluralStringResource(R.plurals.log_intact, log.count, log.count), style = MaterialTheme.typography.bodySmall)
            } else {
                Text(
                    stringResource(R.string.log_broken, log.firstBadSeq ?: 0L),
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.error,
                )
            }
            TextButton(onClick = onExport, enabled = log.count > 0) { Text(stringResource(R.string.log_export)) }
        }
    }
}

/** Day 20: one short safety lesson a day (data/lessons/lessons.json), and "next tip". */
@Composable
private fun TipCard() {
    val context = LocalContext.current
    val book = androidx.compose.runtime.remember {
        try {
            io.github.dipro20debnath.nirapotta.core.rules.LessonBook.parse(context.assets.open("lessons/lessons.json").bufferedReader().use { it.readText() })
        } catch (_: java.io.IOException) {
            null
        }
    } ?: return
    var offset by androidx.compose.runtime.saveable.rememberSaveable { androidx.compose.runtime.mutableIntStateOf(0) }
    val lesson = book.forDay(java.time.LocalDate.now().toEpochDay(), offset)
    val lang = LocalConfiguration.current.locales[0].language
    OutlinedCard(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(Spacing.l), verticalArrangement = Arrangement.spacedBy(Spacing.xs)) {
            Text(stringResource(R.string.tip_header), style = MaterialTheme.typography.labelLarge, color = MaterialTheme.colorScheme.primary)
            key(offset) {
                Column(if (offset > 0) Modifier.reveal(sideways = true) else Modifier, verticalArrangement = Arrangement.spacedBy(Spacing.xs)) {
                    Text(lesson.title.get(lang), style = MaterialTheme.typography.titleMedium)
                    Text(lesson.body.get(lang), style = MaterialTheme.typography.bodyMedium)
                }
            }
            TextButton(onClick = { offset++ }) { Text(stringResource(R.string.tip_next)) }
        }
    }
}
