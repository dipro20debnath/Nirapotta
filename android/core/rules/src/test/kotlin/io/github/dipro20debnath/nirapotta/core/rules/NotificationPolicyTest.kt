package io.github.dipro20debnath.nirapotta.core.rules

import io.github.dipro20debnath.nirapotta.core.model.InstalledApp
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class NotificationPolicyTest {
    private fun app(pkg: String) = InstalledApp(
        packageName = pkg, label = pkg, versionName = null, versionCode = 1, isSystem = false,
        installer = null, initiator = null, firstInstallMillis = 0, lastUpdateMillis = 0, signerSha256 = emptyList(),
    )

    private fun rule(id: String, severity: String, ioc: String? = null) = RuleSpec(id, severity, AndroidMatch(ioc = ioc))

    private fun f(pkg: String, id: String, severity: String, ioc: String? = null) = Finding(rule(id, severity, ioc), app(pkg))

    private val now = 1_800_000_000_000L
    private val hour = 60L * 60 * 1000

    @Test
    fun priorityMatrix() {
        assertEquals(NotificationPolicy.CHANNEL_CRITICAL, NotificationPolicy.channelFor(Severity.Critical))
        assertEquals(NotificationPolicy.CHANNEL_HIGH, NotificationPolicy.channelFor(Severity.High))
        assertNull(NotificationPolicy.channelFor(Severity.Medium))
        assertNull(NotificationPolicy.channelFor(Severity.Low))
    }

    @Test
    fun oneNotificationPerAppWithItsWorstFinding() {
        val p = NotificationPolicy.plan(listOf(f("a", "AND-1", "high"), f("a", "AND-2", "critical"), f("a", "AND-3", "medium")), emptyMap(), now)
        assertEquals(listOf("AND-2"), p.show.map { it.rule.id })
    }

    @Test
    fun mediumAndPhoneWideNeverNotify() {
        val phoneWide = Finding(rule("AND-020", "high"), null)
        assertTrue(NotificationPolicy.plan(listOf(f("a", "AND-1", "medium"), phoneWide), emptyMap(), now).show.isEmpty())
    }

    @Test
    fun sameAppAndRuleOnlyOnceADay() {
        val first = NotificationPolicy.plan(listOf(f("a", "AND-1", "high")), emptyMap(), now)
        assertEquals(1, first.show.size)
        assertTrue(NotificationPolicy.plan(listOf(f("a", "AND-1", "high")), first.recent, now + 23 * hour).show.isEmpty())
        assertEquals(1, NotificationPolicy.plan(listOf(f("a", "AND-1", "high")), first.recent, now + 25 * hour).show.size)
    }

    @Test
    fun atMostThreePerCheckMostSevereFirst() {
        val many = listOf(f("a", "AND-1", "high"), f("b", "AND-1", "high"), f("c", "AND-1", "high"), f("d", "AND-9", "critical"), f("e", "AND-1", "high"))
        val p = NotificationPolicy.plan(many, emptyMap(), now)
        assertEquals(3, p.show.size)
        assertEquals("d", p.show.first().app!!.packageName)
        assertEquals(2, p.held)
    }

    @Test
    fun stalkerwareIsDiscreet() {
        assertTrue(NotificationPolicy.isDiscreet(f("spy", "AND-001", "critical", ioc = "stalkerware")))
        assertFalse(NotificationPolicy.isDiscreet(f("bkash.fake", "AND-010", "critical")))
    }

    @Test
    fun recentRoundTripsAndSkipsJunk() {
        val m = mapOf("com.x|AND-1" to 5L, "com.y|AND-2" to 7L)
        assertEquals(m, NotificationPolicy.decode(NotificationPolicy.encode(m) + setOf("junk", "=5", "a=b")))
    }
}
