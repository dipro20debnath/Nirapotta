package io.github.dipro20debnath.nirapotta.core.rules

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

/** data/links/link-cases.json: the same 60 links Windows' LinkCheckerTests checks. */
class LinkCheckerTest {
    private val rules = LinkRules.parse(File(System.getProperty("links.rules")).readText())
    private val cases = Json.parseToJsonElement(File(System.getProperty("links.cases")).readText()).jsonObject
    private val feed = cases["feedDomains"]!!.jsonArray.map { it.jsonPrimitive.content }.toSet()

    @Test
    fun everySharedCaseGivesTheSameAnswerAsWindows() {
        val wrong = mutableListOf<String>()
        val all = cases["cases"]!!.jsonArray
        for (c in all) {
            val o = c.jsonObject
            val input = o["input"]!!.jsonPrimitive.content
            val verdict = o["verdict"]!!.jsonPrimitive.content
            val codes = o["codes"]!!.jsonArray.joinToString(",") { it.jsonPrimitive.content }
            val report = LinkChecker(rules) { it in feed }.check(input)
            val got = report.findings.map { it.code }.sorted().joinToString(",")
            if (!report.verdict.name.equals(verdict, ignoreCase = true) || got != codes) {
                wrong += "$input -> ${report.verdict} [$got], expected $verdict [$codes]"
            }
        }
        assertTrue(wrong.joinToString("\n"), wrong.isEmpty())
        assertTrue("at least 50 test links", all.size >= 50)
    }

    @Test
    fun everyCodeHasATestLink() {
        val used = cases["cases"]!!.jsonArray.flatMap { c -> c.jsonObject["codes"]!!.jsonArray.map { it.jsonPrimitive.content } }.toSet()
        assertEquals(LinkChecker.CODES.toSet(), used)
    }

    @Test
    fun impersonationNamesTheBrandAndItsRealSite() {
        val f = LinkChecker(rules).check("https://bkash-bonus.example/login").findings.single()
        assertEquals("bKash", f.facts["brand"])
        assertEquals("bkash.com", f.facts["official"])
    }

    @Test
    fun withoutAFeedTheReportSaysSo() {
        assertFalse(LinkChecker(rules).check("https://example.com").feedChecked)
    }

    @Test
    fun aUnicodeHostIsCheckedAsPunycode() {
        val report = LinkChecker(rules).check("https://bkаsh-login.example/") // Cyrillic а
        assertEquals(LinkVerdict.Danger, report.verdict)
        assertTrue(report.host!!.startsWith("xn--"))
    }

    @Test
    fun typoIsOneSwapOrOneExtraLetter() {
        assertTrue(LinkChecker.isTypoOf("bksah", "bkash"))
        assertTrue(LinkChecker.isTypoOf("bkassh", "bkash"))
        assertFalse(LinkChecker.isTypoOf("bash", "bkash"))
        assertFalse(LinkChecker.isTypoOf("nagar", "nagad"))
    }
}
