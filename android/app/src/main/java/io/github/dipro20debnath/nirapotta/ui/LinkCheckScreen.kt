package io.github.dipro20debnath.nirapotta.ui

import io.github.dipro20debnath.nirapotta.core.model.Sign
import io.github.dipro20debnath.nirapotta.core.designsystem.LookingLens
import androidx.compose.ui.unit.dp
import androidx.compose.runtime.key
import androidx.compose.foundation.layout.size
import android.content.Context
import android.graphics.ImageDecoder
import android.net.Uri
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Row
import androidx.compose.material3.OutlinedButton
import androidx.compose.runtime.rememberCoroutineScope
import androidx.core.content.FileProvider
import io.github.dipro20debnath.nirapotta.core.rules.MessageChecker
import io.github.dipro20debnath.nirapotta.core.rules.MessageReport
import io.github.dipro20debnath.nirapotta.core.rules.MessageRules
import io.github.dipro20debnath.nirapotta.core.rules.QrContent
import androidx.compose.ui.platform.LocalConfiguration
import io.github.dipro20debnath.nirapotta.core.rules.QrDecoder
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.OutlinedCard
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
import androidx.compose.ui.text.style.TextAlign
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
 * Day 18: or read a QR code from a picture or a photo (ZXing, no permission, nothing leaves the phone).
 */
@Composable
fun LinkCheckScreen(initialText: String?, onBack: () -> Unit) {
    BackHandler(onBack = onBack)
    val context = LocalContext.current
    val checker = remember {
        LinkChecker(LinkRules.parse(context.assets.open("links/link-rules.json").bufferedReader().use { it.readText() }))
    }
    val messages = remember {
        MessageChecker(MessageRules.parse(context.assets.open("messages/scam-signals.json").bufferedReader().use { it.readText() }))
    }
    var text by rememberSaveable { mutableStateOf(initialText.orEmpty().take(LinkChecker.MAX_INPUT)) }
    var report by remember { mutableStateOf(if (text.isBlank()) null else checker.check(text)) }
    var message by remember { mutableStateOf(if (text.isBlank()) null else messages.check(text)) }
    var qr by remember { mutableStateOf<QrContent?>(null) }
    var qrMissing by remember { mutableStateOf(false) }
    var reading by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()

    fun readQr(uri: Uri?, cleanUp: () -> Unit = {}) {
        if (uri == null) return
        scope.launch {
            reading = true
            val raw = try {
                withContext(Dispatchers.Default) { decodeQr(context, uri) }
            } finally {
                reading = false
            }
            cleanUp()
            qrMissing = raw == null
            val content = raw?.let { QrContent.of(it, checker) }
            qr = content
            report = (content as? QrContent.Link)?.report
            message = null
            if (raw != null) text = raw.take(LinkChecker.MAX_INPUT)
        }
    }
    val pickPicture = rememberLauncherForActivityResult(ActivityResultContracts.PickVisualMedia()) { readQr(it) }
    // The phone's own camera app takes the photo into our cache: no camera permission for Nirapotta.
    val photo = remember { File(context.cacheDir, "qr/photo.jpg") }
    val takePhoto = rememberLauncherForActivityResult(ActivityResultContracts.TakePicture()) { ok ->
        if (ok) readQr(FileProvider.getUriForFile(context, "${context.packageName}.files", photo)) { photo.delete() } else photo.delete()
    }

    Surface(color = MaterialTheme.colorScheme.background, modifier = Modifier.fillMaxSize()) {
        Column(
            modifier = Modifier.safeDrawingPadding().verticalScroll(rememberScrollState()).padding(Spacing.xl),
            verticalArrangement = Arrangement.spacedBy(Spacing.l),
        ) {
            TextButton(onClick = onBack) {
                Mark("‹ ", spoken = null)
                Text(stringResource(R.string.inv_back_home))
            }
            Text(stringResource(R.string.link_header), style = MaterialTheme.typography.headlineSmall, modifier = Modifier.semantics { heading() })
            // Day 23: the instruction sits above the box; a long label wrapped at 200% text and
            // its second line ran over the box's border.
            Text(stringResource(R.string.link_placeholder), style = MaterialTheme.typography.bodyMedium)
            OutlinedTextField(
                value = text,
                onValueChange = { if (it.length <= LinkChecker.MAX_INPUT) text = it },
                label = { Text(stringResource(R.string.link_field_label)) },
                minLines = 2,
                modifier = Modifier.fillMaxWidth(),
            )
            Button(
                onClick = { qr = null; qrMissing = false; report = checker.check(text); message = messages.check(text) },
                enabled = text.isNotBlank(),
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text(stringResource(R.string.link_check))
            }
            // Day 27: the same height when one label wraps (English at 360 dp).
            Row(horizontalArrangement = Arrangement.spacedBy(Spacing.s), modifier = Modifier.fillMaxWidth().height(IntrinsicSize.Min)) {
                OutlinedButton(
                    onClick = { pickPicture.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) },
                    modifier = Modifier.weight(1f).fillMaxHeight(),
                ) { Text(stringResource(R.string.qr_from_picture), textAlign = TextAlign.Center) }
                OutlinedButton(
                    onClick = {
                        photo.parentFile?.mkdirs()
                        takePhoto.launch(FileProvider.getUriForFile(context, "${context.packageName}.files", photo))
                    },
                    modifier = Modifier.weight(1f).fillMaxHeight(),
                ) { Text(stringResource(R.string.qr_take_photo), textAlign = TextAlign.Center) }
            }
            if (reading) LookingLens(Modifier.size(32.dp))
            if (qrMissing) Text(stringResource(R.string.qr_not_found), style = MaterialTheme.typography.bodyMedium)
            qr?.takeIf { it !is QrContent.Link }?.let { QrCard(it) }
            // The sign is drawn anew for each answer.
            report?.let { key(it, message) { Result(it, message) } }
        }
    }
}

@Composable
private fun Result(report: LinkReport, message: MessageReport?) {
    // The worse of the two: a harmless link inside a message asking for a PIN is still a scam.
    val verdict = maxOf(report.verdict, message?.verdict ?: LinkVerdict.NotALink)
    val (verdictText, band) = when (verdict) {
        LinkVerdict.Danger -> R.string.link_verdict_danger to ScoreBand.Critical
        LinkVerdict.Caution -> R.string.link_verdict_caution to ScoreBand.NeedsAttention
        LinkVerdict.NoKnownSigns -> R.string.link_verdict_no_known_signs to ScoreBand.Good
        LinkVerdict.NotALink -> R.string.link_verdict_not_a_link to null
    }
    // A lens, not a tick, when nothing known was found: that does not prove the link safe (decision 051).
    val sign = when (verdict) {
        LinkVerdict.Danger -> Sign.Danger
        LinkVerdict.Caution -> Sign.Caution
        LinkVerdict.NoKnownSigns -> Sign.NothingFound
        LinkVerdict.NotALink -> null
    }
    Row(horizontalArrangement = Arrangement.spacedBy(Spacing.s)) {
        if (sign != null && band != null) DrawnMark(sign, spoken = null, color = band.color())
        Text(
            stringResource(verdictText),
            style = MaterialTheme.typography.titleMedium,
            fontWeight = FontWeight.SemiBold,
            color = band?.color() ?: MaterialTheme.colorScheme.onSurfaceVariant,
            modifier = Modifier.semantics { liveRegion = LiveRegionMode.Assertive },
        )
    }
    val bangla = LocalConfiguration.current.locales[0].language == "bn"
    message?.signals?.forEach { signal ->
        val (severity, signalBand) = when (signal.level) {
            LinkSeverity.High -> R.string.link_severity_high to ScoreBand.Critical
            LinkSeverity.Medium -> R.string.link_severity_medium to ScoreBand.NeedsAttention
            LinkSeverity.Low -> R.string.link_severity_low to ScoreBand.Good
        }
        OutlinedCard(Modifier.fillMaxWidth()) {
            Column(Modifier.padding(Spacing.l), verticalArrangement = Arrangement.spacedBy(Spacing.s)) {
                Text("${if (bangla) signal.title.bn else signal.title.en} · ${stringResource(severity)}", style = MaterialTheme.typography.titleSmall, color = signalBand.color())
                Text(if (bangla) signal.why.bn else signal.why.en, style = MaterialTheme.typography.bodyMedium)
            }
        }
    }
    report.host?.let {
        // Android has no internet permission, so the threat list is never available here.
        Text(stringResource(R.string.link_target_no_feed, it), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
    }
    for (f in report.findings) FindingCard(f)
    if (report.host != null || !message?.signals.isNullOrEmpty()) {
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
    OutlinedCard(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(Spacing.l), verticalArrangement = Arrangement.spacedBy(Spacing.s)) {
            Text("${stringResource(title)} · ${stringResource(severity)}", style = MaterialTheme.typography.titleSmall, color = band.color())
            Text(body, style = MaterialTheme.typography.bodyMedium)
        }
    }
}

/** Reads the picture at a small enough size for ZXing; null when it cannot be read or holds no QR code. */
private fun decodeQr(context: Context, uri: Uri): String? = try {
    val bitmap = ImageDecoder.decodeBitmap(ImageDecoder.createSource(context.contentResolver, uri)) { decoder, info, _ ->
        val longest = maxOf(info.size.width, info.size.height)
        if (longest > 1600) decoder.setTargetSampleSize((longest + 1599) / 1600)
        decoder.allocator = ImageDecoder.ALLOCATOR_SOFTWARE
    }
    val px = IntArray(bitmap.width * bitmap.height)
    bitmap.getPixels(px, 0, bitmap.width, 0, 0, bitmap.width, bitmap.height)
    QrDecoder.decode(bitmap.width, bitmap.height, px).also { bitmap.recycle() }
} catch (_: java.io.IOException) {
    null
} catch (_: IllegalArgumentException) {
    null
}

@Composable
private fun QrCard(content: QrContent) {
    val (title, body, band) = when (content) {
        is QrContent.Payment -> Triple(
            R.string.qr_payment_title,
            listOfNotNull(
                stringResource(R.string.qr_payment_to, content.merchantName ?: "?", content.city ?: "?"),
                content.amount?.let { stringResource(R.string.qr_payment_amount, it, content.currency ?: "") },
                stringResource(if (content.checksumOk) R.string.qr_payment_check else R.string.qr_payment_bad),
            ).joinToString("\n"),
            if (content.checksumOk) ScoreBand.Good else ScoreBand.Critical,
        )
        is QrContent.Wifi -> Triple(
            R.string.qr_wifi_title,
            stringResource(R.string.qr_wifi, content.ssid, content.security.ifEmpty { "nopass" }) +
                (if (content.weak) "\n" + stringResource(R.string.qr_wifi_weak) else ""),
            if (content.weak) ScoreBand.NeedsAttention else ScoreBand.Good,
        )
        is QrContent.Action -> when {
            content.kind == "tel" && (content.target.contains('*') || content.target.contains('#')) ->
                Triple(R.string.qr_ussd_title, stringResource(R.string.qr_ussd, content.target), ScoreBand.Critical)
            content.kind == "tel" -> Triple(R.string.qr_call_title, stringResource(R.string.qr_call, content.target), ScoreBand.NeedsAttention)
            else -> Triple(R.string.qr_sms_title, stringResource(R.string.qr_sms, content.target, content.body.orEmpty()), ScoreBand.NeedsAttention)
        }
        is QrContent.Text -> Triple(R.string.qr_text_title, content.text, ScoreBand.Good)
        is QrContent.Link -> return
    }
    OutlinedCard(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(Spacing.l), verticalArrangement = Arrangement.spacedBy(Spacing.s)) {
            Text(stringResource(title), style = MaterialTheme.typography.titleSmall, color = band.color())
            Text(body, style = MaterialTheme.typography.bodyMedium)
        }
    }
}
