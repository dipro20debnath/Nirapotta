package io.github.dipro20debnath.nirapotta.ui

import io.github.dipro20debnath.nirapotta.core.model.PRIVACY_POLICY_URL
import androidx.core.net.toUri
import androidx.compose.ui.platform.LocalContext
import android.content.Intent
import android.content.ActivityNotFoundException
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.tooling.preview.Preview
import androidx.compose.ui.unit.dp
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.core.designsystem.NirapottaTheme
import io.github.dipro20debnath.nirapotta.core.designsystem.Shield
import io.github.dipro20debnath.nirapotta.core.designsystem.Spacing
import io.github.dipro20debnath.nirapotta.core.designsystem.reveal
import io.github.dipro20debnath.nirapotta.core.model.AppLanguage

private const val STEP_WELCOME = 0
private const val STEP_LANGUAGE = 1
private const val STEP_CONSENT = 2
private const val STEP_COUNT = 3

/**
 * First-run flow (docs/WIREFRAMES.md §2): welcome → language and simple mode →
 * what we check and consent. This is also the Play "prominent disclosure": it
 * comes before any permission request, and "Agree" and "No" look the same.
 */
@Composable
fun OnboardingScreen(
    language: AppLanguage,
    simpleMode: Boolean,
    onLanguageChange: (AppLanguage) -> Unit,
    onSimpleModeChange: (Boolean) -> Unit,
    onConsent: (granted: Boolean) -> Unit,
    startAtConsent: Boolean = false,
) {
    // Saveable: changing the language recreates the activity, and the user must stay on the same step.
    var step by rememberSaveable { mutableIntStateOf(if (startAtConsent) STEP_CONSENT else STEP_WELCOME) }

    Surface(color = MaterialTheme.colorScheme.background, modifier = Modifier.fillMaxSize()) {
        Column(Modifier.safeDrawingPadding().padding(Spacing.xl)) {
            Text(
                stringResource(R.string.onb_step_of, step + 1, STEP_COUNT),
                style = MaterialTheme.typography.labelMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            Column(
                Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(vertical = Spacing.l),
                verticalArrangement = Arrangement.spacedBy(Spacing.l),
            ) {
                key(step) {
                    Column(Modifier.reveal(), verticalArrangement = Arrangement.spacedBy(Spacing.l)) {
                        when (step) {
                            STEP_WELCOME -> WelcomeStep()
                            STEP_LANGUAGE -> LanguageStep(language, simpleMode, onLanguageChange, onSimpleModeChange)
                            else -> ConsentStep()
                        }
                    }
                }
            }
            if (step < STEP_CONSENT) {
                Button(onClick = { step++ }, modifier = Modifier.fillMaxWidth()) {
                    Text(stringResource(if (step == STEP_WELCOME) R.string.onb_start else R.string.onb_next))
                }
                if (step == STEP_LANGUAGE) {
                    TextButton(onClick = { step-- }, modifier = Modifier.fillMaxWidth()) { Text(stringResource(R.string.onb_back)) }
                }
            } else {
                // Same component, same size: neither choice is pushed on the user.
                Row(horizontalArrangement = Arrangement.spacedBy(Spacing.m)) {
                    OutlinedButton(onClick = { onConsent(true) }, modifier = Modifier.weight(1f)) { Text(stringResource(R.string.onb_agree)) }
                    OutlinedButton(onClick = { onConsent(false) }, modifier = Modifier.weight(1f)) { Text(stringResource(R.string.onb_decline)) }
                }
                Text(
                    stringResource(R.string.onb_decline_hint),
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    modifier = Modifier.padding(top = Spacing.s),
                )
                if (!startAtConsent) {
                    TextButton(onClick = { step-- }, modifier = Modifier.fillMaxWidth()) { Text(stringResource(R.string.onb_back)) }
                }
            }
        }
    }
}

@Composable
private fun WelcomeStep() {
    Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(Spacing.l), modifier = Modifier.fillMaxWidth()) {
        Shield(description = stringResource(R.string.app_name), modifier = Modifier.size(112.dp), drawItself = true)
        Text(
            stringResource(R.string.onb_welcome_title),
            style = MaterialTheme.typography.headlineSmall,
            modifier = Modifier.semantics { heading() },
        )
        Text(stringResource(R.string.onb_welcome_body), style = MaterialTheme.typography.bodyLarge, textAlign = TextAlign.Center)
        Text(
            stringResource(R.string.onb_welcome_private),
            style = MaterialTheme.typography.bodyMedium,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            textAlign = TextAlign.Center,
        )
    }
}

@Composable
private fun LanguageStep(
    language: AppLanguage,
    simpleMode: Boolean,
    onLanguageChange: (AppLanguage) -> Unit,
    onSimpleModeChange: (Boolean) -> Unit,
) {
    Text(stringResource(R.string.onb_lang_title), style = MaterialTheme.typography.headlineSmall, modifier = Modifier.semantics { heading() })
    Column(Modifier.selectableGroup()) {
        // Language names are written in their own script so anyone can find theirs.
        for ((option, label) in listOf(AppLanguage.Bangla to "বাংলা", AppLanguage.English to "English")) {
            Row(
                Modifier
                    .fillMaxWidth()
                    .selectable(selected = language == option, role = Role.RadioButton, onClick = { onLanguageChange(option) })
                    .padding(vertical = Spacing.s),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                RadioButton(selected = language == option, onClick = null)
                Text(label, style = MaterialTheme.typography.titleMedium, modifier = Modifier.padding(start = Spacing.m))
            }
        }
    }
    Row(
        Modifier
            .fillMaxWidth()
            .toggleable(value = simpleMode, role = Role.Checkbox, onValueChange = onSimpleModeChange)
            .padding(vertical = Spacing.s),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Checkbox(checked = simpleMode, onCheckedChange = null)
        Column(Modifier.padding(start = Spacing.m)) {
            Text(stringResource(R.string.onb_simple), style = MaterialTheme.typography.titleMedium)
            Text(stringResource(R.string.onb_simple_hint), style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
    }
}

@Composable
private fun ConsentStep() {
    Text(stringResource(R.string.onb_consent_title), style = MaterialTheme.typography.headlineSmall, modifier = Modifier.semantics { heading() })
    Text(stringResource(R.string.onb_we_check), style = MaterialTheme.typography.titleMedium, modifier = Modifier.semantics { heading() })
    for (item in listOf(R.string.onb_we_check_1, R.string.onb_we_check_2, R.string.onb_we_check_3, R.string.onb_we_check_4)) {
        Bullet("✓", stringResource(item))
    }
    Text(stringResource(R.string.onb_we_dont), style = MaterialTheme.typography.titleMedium, modifier = Modifier.semantics { heading() })
    for (item in listOf(R.string.onb_we_dont_1, R.string.onb_we_dont_2)) {
        Bullet("✕", stringResource(item))
    }
    Text(stringResource(R.string.onb_on_device), style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
    PrivacyPolicyLink()
}

/** Opens the full privacy policy in the browser (the app itself needs no internet permission for this). */
@Composable
fun PrivacyPolicyLink() {
    val context = LocalContext.current
    TextButton(onClick = {
        try {
            context.startActivity(Intent(Intent.ACTION_VIEW, PRIVACY_POLICY_URL.toUri()))
        } catch (_: ActivityNotFoundException) {
            // No browser installed: nothing to open.
        }
    }) { Text(stringResource(R.string.privacy_policy_link)) }
}

@Composable
private fun Bullet(mark: String, text: String) {
    Row {
        // The heading above ("We check" / "We never") already says which list this is.
        Mark(mark, spoken = null, modifier = Modifier.padding(end = Spacing.m), style = MaterialTheme.typography.bodyLarge)
        Text(text, style = MaterialTheme.typography.bodyLarge)
    }
}

@Preview(showBackground = true)
@Composable
private fun ConsentPreview() {
    NirapottaTheme {
        OnboardingScreen(AppLanguage.Bangla, false, {}, {}, {}, startAtConsent = true)
    }
}
