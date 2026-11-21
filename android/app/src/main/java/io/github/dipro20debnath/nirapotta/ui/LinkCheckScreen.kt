package io.github.dipro20debnath.nirapotta.ui

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.core.designsystem.Spacing
import io.github.dipro20debnath.nirapotta.core.designsystem.color
import io.github.dipro20debnath.nirapotta.core.model.ScoreBand
import io.github.dipro20debnath.nirapotta.core.rules.LinkChecker
import io.github.dipro20debnath.nirapotta.core.rules.LinkFinding
import io.github.dipro20debnath.nirapotta.core.rules.LinkReport
import io.github.dipro20debnath.nirapotta.core.rules.LinkRules
import io.github.dipro20debnath.nirapotta.core.rules.LinkSeverity
import io.github.dipro20debnath.nirapotta.core.rules.LinkVerdict

/**
 * Day 17: paste a link (or a whole SMS), or share it here from Messages or WhatsApp. Checked on
 * the phone with the same rules as Windows (data/links); the link is never opened, sent or stored.
 */
@Composable
fun LinkCheckScreen(initialText: String?, onBack: () -> Unit) {
    BackHandler(onBack = onBack)
    val context = LocalContext.current
    val checker = remember {
        LinkChecker(LinkRules.parse(context.assets.open("links/link-rules.json").bufferedReader().use { it.readText() }))
    }
    var text by rememberSaveable { mutableStateOf(initialText.orEmpty().take(LinkChecker.MAX_INPUT)) }
    var report by remember { mutableStateOf(if (text.isBlank()) null else checker.check(text)) }

    Surface(color = MaterialTheme.colorScheme.background, modifier = Modifier.fillMaxSize()) {
        Column(
            modifier = Modifier.safeDrawingPadding().verticalScroll(rememberScrollState()).padding(Spacing.xl),
            verticalArrangement = Arrangement.spacedBy(Spacing.l),
        ) {
            TextButton(onClick = onBack) { Text(stringResource(R.string.inv_back_home)) }
            Text(stringResource(R.string.link_header), style = MaterialTheme.typography.headlineSmall, modifier = Modifier.semantics { heading() })
            OutlinedTextField(
                value = text,
                onValueChange = { if (it.length <= LinkChecker.MAX_INPUT) text = it },
                label = { Text(stringResource(R.string.link_placeholder)) },
                minLines = 2,
                modifier = Modifier.fillMaxWidth(),
            )
            Button(onClick = { report = checker.check(text) }, enabled = text.isNotBlank(), modifier = Modifier.fillMaxWidth()) {
                Text(stringResource(R.string.link_check))
            }
            report?.let { Result(it) }
        }
    }
}

@Composable
private fun Result(report: LinkReport) {
    val (verdictText, band) = when (report.verdict) {
        LinkVerdict.Danger -> R.string.link_verdict_danger to ScoreBand.Critical
        LinkVerdict.Caution -> R.string.link_verdict_caution to ScoreBand.NeedsAttention
        LinkVerdict.NoKnownSigns -> R.string.link_verdict_no_known_signs to ScoreBand.Good
        LinkVerdict.NotALink -> R.string.link_verdict_not_a_link to null
    }
    Text(
        stringResource(verdictText),
        style = MaterialTheme.typography.titleMedium,
        fontWeight = FontWeight.SemiBold,
        color = band?.color() ?: MaterialTheme.colorScheme.onSurfaceVariant,
        modifier = Modifier.semantics { liveRegion = LiveRegionMode.Assertive },
    )
    report.host?.let {
        // Android has no internet permission, so the threat list is never available here.
        Text(stringResource(R.string.link_target_no_feed, it), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
    }
    for (f in report.findings) FindingCard(f)
    if (report.host != null) {
        Text(stringResource(R.string.link_advice), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
    }
}

@Composable
private fun FindingCard(f: LinkFinding) {
    fun fact(key: String) = f.facts[key].orEmpty()
    val (title, body) = when (f.code) {
        "feed-listed" -> R.string.link_feed_listed_title to stringResource(R.string.link_feed_listed, fact("domain"))
        "brand-impersonation" -> R.string.link_brand_impersonation_title to stringResource(R.string.link_brand_impersonation, fact("brand"), fact("official"), fact("domain"))
        "brand-typo" -> R.string.link_brand_typo_title to stringResource(R.string.link_brand_typo, fact("brand"), fact("official"), fact("domain"))
        "brand-unconfirmed" -> R.string.link_brand_unconfirmed_title to stringResource(R.string.link_brand_unconfirmed, fact("brand"), fact("domain"))
        "userinfo-trick" -> R.string.link_userinfo_trick_title to stringResource(R.string.link_userinfo_trick, fact("shown"), fact("host"))
        "app-download" -> R.string.link_app_download_title to stringResource(R.string.link_app_download)
        "app-download-official" -> R.string.link_app_download_title to stringResource(R.string.link_app_download_official, fact("brand"))
        "shortener" -> R.string.link_shortener_title to stringResource(R.string.link_shortener, fact("domain"))
        "ip-address" -> R.string.link_ip_address_title to stringResource(R.string.link_ip_address, fact("host"))
        "international-letters" -> R.string.link_international_letters_title to stringResource(R.string.link_international_letters, fact("shown"), fact("host"))
        "scholarship-not-gov" -> R.string.link_scholarship_title to stringResource(R.string.link_scholarship, fact("word"), fact("domain"))
        "no-https" -> R.string.link_no_https_title to stringResource(R.string.link_no_https)
        else -> R.string.link_official_site_title to stringResource(R.string.link_official_site, fact("brand"), fact("domain"))
    }
    val (severity, band) = when (f.severity) {
        LinkSeverity.High -> R.string.link_severity_high to ScoreBand.Critical
        LinkSeverity.Medium -> R.string.link_severity_medium to ScoreBand.NeedsAttention
        LinkSeverity.Low -> R.string.link_severity_low to ScoreBand.Good
    }
    Card(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(Spacing.l), verticalArrangement = Arrangement.spacedBy(Spacing.s)) {
            Text("${stringResource(title)} · ${stringResource(severity)}", style = MaterialTheme.typography.titleSmall, color = band.color())
            Text(body, style = MaterialTheme.typography.bodyMedium)
        }
    }
}
