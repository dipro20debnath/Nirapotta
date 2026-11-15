package io.github.dipro20debnath.nirapotta.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.tooling.preview.Preview
import androidx.compose.ui.unit.dp
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.core.designsystem.NirapottaTheme
import io.github.dipro20debnath.nirapotta.core.designsystem.Shield
import io.github.dipro20debnath.nirapotta.core.designsystem.Spacing

/** @param mayScan false when the user chose "না" on the consent step. */
@Composable
fun HomeScreen(mayScan: Boolean = true, onReviewConsent: () -> Unit = {}) {
    Surface(color = MaterialTheme.colorScheme.background, modifier = Modifier.fillMaxSize()) {
        Column(
            modifier = Modifier
                .safeDrawingPadding()
                .verticalScroll(rememberScrollState())
                .padding(Spacing.xl),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(Spacing.xl),
        ) {
            Text(stringResource(R.string.home_title), style = MaterialTheme.typography.headlineSmall)
            Shield(
                description = stringResource(R.string.home_not_scanned),
                modifier = Modifier.size(140.dp),
            )
            Card(Modifier.fillMaxWidth()) {
                Column(Modifier.padding(Spacing.xl), verticalArrangement = Arrangement.spacedBy(Spacing.s)) {
                    Text(stringResource(R.string.home_not_scanned), style = MaterialTheme.typography.titleMedium)
                    Text(stringResource(R.string.home_not_scanned_body), style = MaterialTheme.typography.bodyMedium)
                }
            }
            if (!mayScan) {
                Text(stringResource(R.string.home_no_consent), style = MaterialTheme.typography.bodyMedium)
                TextButton(onClick = onReviewConsent) { Text(stringResource(R.string.home_review_consent)) }
            }
            // Enabled on Day 4, when the app inventory scan exists.
            Button(onClick = {}, enabled = false, modifier = Modifier.fillMaxWidth()) {
                Text(stringResource(R.string.home_scan_button))
            }
            Text(
                stringResource(R.string.home_scan_soon),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            Spacer(Modifier.height(Spacing.s))
            Text(
                stringResource(R.string.home_privacy),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
}

@Preview(showBackground = true)
@Composable
private fun HomePreview() {
    NirapottaTheme { HomeScreen() }
}
