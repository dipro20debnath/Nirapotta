package io.github.dipro20debnath.nirapotta.core.rules

import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import java.net.IDN
import java.net.URI
import java.net.URISyntaxException
import java.text.Normalizer

/** What the checker concludes. It never says "safe": only that it found no known warning sign. */
enum class LinkVerdict { NotALink, NoKnownSigns, Caution, Danger }

/** High makes the verdict Danger, Medium Caution; Low is a note (e.g. "this is bKash's known site"). */
enum class LinkSeverity { Low, Medium, High }

/** [code] is stable and shared with Windows and data/links/link-cases.json. */
data class LinkFinding(val code: String, val severity: LinkSeverity, val facts: Map<String, String>)

data class LinkReport(
    val verdict: LinkVerdict,
    val url: String?,
    val host: String?,
    val domain: String?,
    val findings: List<LinkFinding>,
    /** False when no threat list was available (always on Android: the app has no internet). */
    val feedChecked: Boolean,
) {
    companion object {
        val NotALink = LinkReport(LinkVerdict.NotALink, null, null, null, emptyList(), false)
    }
}

@Serializable
data class LinkBrand(val id: String, val name: String, val tokens: List<String>, val official: List<String> = emptyList())

/** data/links/link-rules.json. */
@Serializable
data class LinkRules(val brands: List<LinkBrand>, val shorteners: List<String>, val scholarshipWords: List<String>) {
    companion object {
        private val json = Json { ignoreUnknownKeys = true }
        fun parse(text: String): LinkRules = json.decodeFromString(serializer(), text)
    }
}

/**
 * Looks at a pasted link without opening it: threat list, look-alike names of bKash and others,
 * hidden destinations (user@host, shorteners), app downloads, international look-alike letters.
 * The same rules as Windows' Nirapotta.Core.Links.LinkChecker; both pass data/links/link-cases.json.
 */
class LinkChecker(private val rules: LinkRules, private val isFeedDomain: ((String) -> Boolean)? = null) {

    private val shorteners = rules.shorteners.toSet()

    fun check(text: String?): LinkReport {
        if (text.isNullOrBlank() || text.length > MAX_INPUT) return LinkReport.NotALink
        val candidate = findCandidate(text) ?: return LinkReport.NotALink
        val link = parse(candidate.url) ?: return LinkReport.NotALink

        val findings = mutableListOf<LinkFinding>()
        val host = link.host
        if (link.userInfo.isNotEmpty()) {
            // https://bkash.com@evil.example/ opens evil.example; the part before @ is decoration.
            findings += finding("userinfo-trick", LinkSeverity.High, "shown" to link.userInfo, "host" to host)
        }
        if (candidate.typedHttp) findings += finding("no-https", LinkSeverity.Low)

        if (link.ip) {
            findings += finding("ip-address", LinkSeverity.Medium, "host" to host)
            checkPath(link.path, null, findings)
            return report(link, null, findings)
        }

        val labels = host.split('.')
        val domain = registrable(labels)

        isFeedDomain?.let { listed ->
            selfAndParents(labels, domain).firstOrNull(listed)?.let { findings += finding("feed-listed", LinkSeverity.High, "domain" to it) }
        }

        val official = rules.brands.firstOrNull { domain in it.official }
        if (official != null) findings += finding("official-site", LinkSeverity.Low, "brand" to official.name, "domain" to domain)

        val unicodeHost = toUnicode(host)
        if (labels.any { it.startsWith("xn--") }) {
            findings += finding("international-letters", LinkSeverity.Medium, "shown" to unicodeHost, "host" to host)
        }

        checkBrands(unicodeHost, domain, official, findings)

        if (domain in shorteners) findings += finding("shortener", LinkSeverity.Medium, "domain" to domain)

        if (!domain.endsWith(".gov.bd") && !domain.endsWith(".edu.bd")) {
            rules.scholarshipWords.firstOrNull { fold(unicodeHost).contains(it) }?.let {
                findings += finding("scholarship-not-gov", LinkSeverity.Medium, "word" to it, "domain" to domain)
            }
        }

        checkPath(link.path, official, findings)
        return report(link, domain, findings)
    }

    private fun report(link: Link, domain: String?, findings: List<LinkFinding>): LinkReport {
        val verdict = when {
            findings.any { it.severity == LinkSeverity.High } -> LinkVerdict.Danger
            findings.any { it.severity == LinkSeverity.Medium } -> LinkVerdict.Caution
            else -> LinkVerdict.NoKnownSigns
        }
        val ordered = findings.sortedWith(compareByDescending<LinkFinding> { it.severity }.thenBy { it.code })
        return LinkReport(verdict, link.url, link.host, domain, ordered, isFeedDomain != null)
    }

    private fun checkBrands(unicodeHost: String, domain: String, official: LinkBrand?, findings: MutableList<LinkFinding>) {
        // Everything left of the public suffix, folded: "www.bkash-bonus.example" -> "wwwbkashbonus".
        val labels = unicodeHost.split('.')
        val suffixLabels = domain.count { it == '.' }
        val folded = fold(labels.dropLast(suffixLabels).joinToString(""))
        val registrableLabel = fold(labels[labels.size - suffixLabels - 1])

        for (brand in rules.brands) {
            if (brand === official) continue
            val mentioned = brand.tokens.firstOrNull { folded.contains(it) }
            val typo = if (mentioned == null) brand.tokens.firstOrNull { it.length >= 4 && isTypoOf(registrableLabel, it) } else null
            if (mentioned == null && typo == null) continue
            val known = brand.official.isNotEmpty()
            val code = when {
                mentioned != null && known -> "brand-impersonation"
                known -> "brand-typo"
                else -> "brand-unconfirmed"
            }
            findings += if (known) {
                finding(code, LinkSeverity.High, "brand" to brand.name, "official" to brand.official[0], "domain" to domain)
            } else {
                finding(code, LinkSeverity.Medium, "brand" to brand.name, "domain" to domain)
            }
        }
    }

    private fun checkPath(path: String, official: LinkBrand?, findings: MutableList<LinkFinding>) {
        val lower = path.lowercase()
        if (APP_FILE_ENDINGS.any { lower.endsWith(it) }) {
            // Fake bKash and "scholarship" apps (SikkahBot) spread as APK links; even a real
            // company's app is safer from Play Store, so this is only a caution on its own site.
            findings += if (official == null) finding("app-download", LinkSeverity.High)
            else finding("app-download-official", LinkSeverity.Medium, "brand" to official.name)
        }
    }

    private class Candidate(val url: String, val typedHttp: Boolean)

    private class Link(val url: String, val host: String, val userInfo: String, val path: String, val ip: Boolean)

    /** java.net.URI with the same results as .NET's Uri for what matters here; Unicode hosts become punycode. */
    private fun parse(url: String): Link? {
        val uri = try {
            URI(url)
        } catch (_: URISyntaxException) {
            return null
        }
        val scheme = uri.scheme?.lowercase()
        if (scheme != "http" && scheme != "https") return null
        val authority = uri.rawAuthority ?: return null
        val userInfo = uri.rawUserInfo?.let { decode(it) } ?: ""
        val hostPort = authority.substringAfterLast('@')
        val rawHost = when {
            hostPort.startsWith("[") -> hostPort.substringBefore(']') + "]"
            else -> hostPort.substringBefore(':')
        }
        if (rawHost.isEmpty()) return null
        val ipv6 = rawHost.startsWith("[")
        val host = if (ipv6) rawHost.lowercase() else try {
            IDN.toASCII(decode(rawHost).trimEnd('.'), IDN.ALLOW_UNASSIGNED).lowercase()
        } catch (_: IllegalArgumentException) {
            return null
        }
        if (host.isEmpty()) return null
        val ip = ipv6 || isIpv4(host)
        return Link(uri.toASCIIString(), host, userInfo, uri.path ?: "", ip)
    }

    companion object {
        /** Longer text is not looked at (the UI limits it too). */
        const val MAX_INPUT = 2048

        /** Every finding code; the app has a title and a text for each. */
        val CODES = listOf(
            "feed-listed", "brand-impersonation", "brand-typo", "brand-unconfirmed", "userinfo-trick", "app-download",
            "app-download-official", "shortener", "ip-address", "international-letters", "scholarship-not-gov", "no-https", "official-site",
        )

        // .bd second levels that are registries' own suffixes. Not the full Public Suffix List (docs/LINKS.md).
        private val BD_SECOND_LEVEL = setOf("com", "net", "org", "edu", "ac", "gov", "mil", "info")
        private val TWO_PART_SUFFIXES = setOf(
            "co.uk", "org.uk", "ac.uk", "gov.uk", "com.au", "net.au", "org.au", "co.in", "net.in", "org.in", "gov.in", "ac.in",
            "co.jp", "com.br", "com.cn", "com.my", "com.pk", "com.np", "co.id", "com.sg", "com.tr",
        )
        private val APP_FILE_ENDINGS = listOf(".apk", ".xapk", ".apks")
        private const val TRIM = "()[]{}<>\"'`,;!?।"

        private fun finding(code: String, severity: LinkSeverity, vararg facts: Pair<String, String>) = LinkFinding(code, severity, mapOf(*facts))

        /** The first word that is a web address; text around it (an SMS) is ignored. */
        private fun findCandidate(text: String): Candidate? {
            for (raw in text.split(Regex("\\s+")).filter { it.isNotEmpty() }) {
                val word = raw.trim { it in TRIM }.trimEnd('.', ':')
                when {
                    word.startsWith("http://", ignoreCase = true) -> return Candidate(word, typedHttp = true)
                    word.startsWith("https://", ignoreCase = true) -> return Candidate(word, typedHttp = false)
                    word.contains("://") -> continue
                }
                val hostPart = word.split('/', '?', '#')[0]
                // someone@example.com is an e-mail address, not a link (with a path it is the @ trick).
                if (hostPart.contains('@') && hostPart.length == word.length) continue
                val bareHost = hostPart.substringAfterLast('@').substringBefore(':')
                if (looksLikeHost(bareHost)) return Candidate("http://$word", typedHttp = false)
            }
            return null
        }

        private fun looksLikeHost(host: String): Boolean {
            val labels = host.split('.')
            if (labels.size < 2 || labels.any { it.isEmpty() || it.length > 63 }) return false
            if (labels.size == 4 && labels.all { l -> l.all { it.isDigit() } && l.toIntOrNull()?.let { it in 0..255 } == true }) return true
            val tld = labels.last()
            return (tld.length >= 2 && tld.all { it.isLetter() }) || tld.startsWith("xn--", ignoreCase = true)
        }

        private fun isIpv4(host: String): Boolean {
            val parts = host.split('.')
            return parts.size == 4 && parts.all { p -> p.isNotEmpty() && p.all { it.isDigit() } && (p.toIntOrNull() ?: 256) in 0..255 }
        }

        private fun decode(s: String): String = try {
            // The (String, String) overload: the Charset one needs Android 13.
            java.net.URLDecoder.decode(s.replace("+", "%2B"), "UTF-8")
        } catch (_: IllegalArgumentException) {
            s
        } catch (_: java.io.UnsupportedEncodingException) {
            s
        }

        /** bkash.com for www.bkash.com; nagad.com.bd for www.nagad.com.bd. */
        fun registrable(labels: List<String>): String {
            val n = labels.size
            if (n >= 3 && ((labels[n - 1] == "bd" && labels[n - 2] in BD_SECOND_LEVEL) || "${labels[n - 2]}.${labels[n - 1]}" in TWO_PART_SUFFIXES)) {
                return labels.takeLast(3).joinToString(".")
            }
            return if (n >= 2) labels.takeLast(2).joinToString(".") else labels[0]
        }

        private fun selfAndParents(labels: List<String>, domain: String): List<String> {
            val count = domain.count { it == '.' } + 1
            return (0..labels.size - count).map { labels.drop(it).joinToString(".") }
        }

        private fun toUnicode(host: String): String = try {
            IDN.toUnicode(host, IDN.ALLOW_UNASSIGNED).lowercase()
        } catch (_: IllegalArgumentException) {
            host
        }

        // Letters from other alphabets that look like Latin ones, and digits used as letters.
        private val LOOK_ALIKE = mapOf(
            'а' to 'a', 'е' to 'e', 'о' to 'o', 'р' to 'p', 'с' to 'c', 'у' to 'y', 'х' to 'x', 'і' to 'i', 'ј' to 'j',
            'һ' to 'h', 'ԁ' to 'd', 'ӏ' to 'l', 'к' to 'k', 'ѕ' to 's', 'ԛ' to 'q', 'ԝ' to 'w', 'ս' to 'u', 'ո' to 'n',
            'ο' to 'o', 'α' to 'a', 'ν' to 'v', 'κ' to 'k', 'ρ' to 'p', 'ι' to 'i', 'ɡ' to 'g', 'ı' to 'i', 'ł' to 'l',
            '0' to 'o', '1' to 'l', '3' to 'e', '4' to 'a', '5' to 's', '7' to 't',
        )

        /** Folds look-alikes so "b-ka5h", "bkаsh" (Cyrillic а) and "nagacl" read as bkash and nagad. */
        fun fold(s: String): String {
            val sb = StringBuilder(s.length)
            for (c in Normalizer.normalize(s, Normalizer.Form.NFKC).lowercase()) {
                if (c == '-' || c == '_') continue
                sb.append(LOOK_ALIKE[c] ?: c)
            }
            return sb.toString().replace("rn", "m").replace("vv", "w").replace("cl", "d")
        }

        /** One swapped pair (bksah) or one extra letter (bkassh, nagadd); not a missing or changed letter. */
        fun isTypoOf(s: String, token: String): Boolean {
            if (s == token) return false
            if (s.length == token.length) {
                var i = 0
                while (s[i] == token[i]) i++
                return i < s.length - 1 && s[i] == token[i + 1] && s[i + 1] == token[i] && s.substring(i + 2) == token.substring(i + 2)
            }
            if (s.length == token.length + 1) return s.indices.any { s.removeRange(it, it + 1) == token }
            return false
        }
    }
}
