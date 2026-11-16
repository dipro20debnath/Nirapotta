package io.github.dipro20debnath.nirapotta.core.model

/** Version of docs/PRIVACY_POLICY.md. Bump it to ask every user for consent again. Same value on Windows. */
const val PRIVACY_POLICY_VERSION = "2026-11-16"

/** The full policy; HEAD follows the repository's default branch. Shown in the app (Play requires it there too). */
const val PRIVACY_POLICY_URL = "https://github.com/dipro20debnath/Nirapotta/blob/HEAD/docs/PRIVACY_POLICY.md"

enum class AppLanguage(val tag: String) {
    Bangla("bn"),
    English("en");

    companion object {
        fun fromTag(tag: String?): AppLanguage = entries.firstOrNull { it.tag == tag } ?: Bangla
    }
}

/**
 * @property granted true for "সম্মত", false for "না".
 * @property policyVersion the [PRIVACY_POLICY_VERSION] shown when the user chose.
 */
data class Consent(val granted: Boolean, val policyVersion: String, val atEpochMillis: Long)

data class UserSettings(
    val language: AppLanguage = AppLanguage.Bangla,
    val simpleMode: Boolean = false,
    val onboardingDone: Boolean = false,
    val consent: Consent? = null,
) {
    /** Scanning installed apps needs consent to the current policy version. */
    val mayScan: Boolean get() = consent?.granted == true && consent.policyVersion == PRIVACY_POLICY_VERSION

    /** Onboarding runs again if it never finished or the policy changed since the user chose. */
    val needsOnboarding: Boolean get() = !onboardingDone || consent?.policyVersion != PRIVACY_POLICY_VERSION
}
