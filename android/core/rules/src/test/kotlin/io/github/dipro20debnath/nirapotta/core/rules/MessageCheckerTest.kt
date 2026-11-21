package io.github.dipro20debnath.nirapotta.core.rules

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class MessageCheckerTest {
    private val rules = MessageRules.parse(File(System.getProperty("messages.rules")).readText())
    private val checker = MessageChecker(rules)
    private val cases = Json.parseToJsonElement(File(System.getProperty("messages.cases")).readText()).jsonObject["cases"]!!.jsonArray

    @Test
    fun everyCaseGivesTheExpectedSignals() {
        val wrong = cases.mapNotNull { c ->
            val o = c.jsonObject
            val input = o["input"]!!.jsonPrimitive.content
            val verdict = o["verdict"]!!.jsonPrimitive.content
            val expected = o["signals"]!!.jsonArray.map { it.jsonPrimitive.content }
            val r = checker.check(input)
            val got = r.signals.map { it.id }.sorted()
            if (r.verdict.name.equals(verdict, ignoreCase = true) && got == expected) null else "$input -> ${r.verdict} $got, expected $verdict $expected"
        }
        assertTrue(wrong.joinToString("\n"), wrong.isEmpty())
    }

    @Test
    fun everySignalHasBothLanguagesAndAnExample() {
        val used = cases.flatMap { c -> c.jsonObject["signals"]!!.jsonArray.map { it.jsonPrimitive.content } }.toSet()
        for (s in rules.signals) {
            assertTrue(s.id, s.title.bn.isNotBlank() && s.title.en.isNotBlank() && s.why.bn.isNotBlank() && s.why.en.isNotBlank())
            assertTrue("no test message for ${s.id}", s.id in used)
        }
    }

    @Test
    fun honestMessagesOutnumberNoneOfTheAlarms() {
        // At least a fifth of the cases are honest messages that must stay quiet (no high or medium signal).
        val quiet = cases.count { it.jsonObject["verdict"]!!.jsonPrimitive.content == "noKnownSigns" }
        assertTrue(quiet * 5 >= cases.size)
        assertEquals(LinkVerdict.NotALink, checker.check("  ").verdict)
    }
}
