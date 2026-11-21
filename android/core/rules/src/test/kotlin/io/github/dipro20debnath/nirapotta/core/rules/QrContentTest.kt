package io.github.dipro20debnath.nirapotta.core.rules

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class QrContentTest {
    private val links = LinkChecker(LinkRules.parse(File(System.getProperty("links.rules")).readText()))

    // A made-up shop in the EMVCo layout Bangla QR uses; CRC computed with an independent Python implementation.
    private val payment = "00020101021226320013bd.example.qr0111017000000005204599953030505406250.005802BD5911Rahim Store6005Dhaka63048303"

    @Test
    fun crcMatchesTheStandardCheckValue() = assertEquals("29B1", QrContent.crc16("123456789"))

    @Test
    fun paymentShowsWhoIsPaid() {
        val p = QrContent.of(payment, links) as QrContent.Payment
        assertEquals("Rahim Store", p.merchantName)
        assertEquals("Dhaka", p.city)
        assertEquals("250.00", p.amount)
        assertEquals("BDT", p.currency)
        assertTrue(p.checksumOk)
    }

    @Test
    fun anEditedPaymentCodeFailsItsChecksum() {
        val edited = payment.replace("01700000000", "01900000000")
        assertFalse((QrContent.of(edited, links) as QrContent.Payment).checksumOk)
        assertFalse((QrContent.of(payment.dropLast(1), links) as QrContent.Payment).checksumOk)
    }

    @Test
    fun aLinkIsJudgedByTheLinkChecker() {
        val l = QrContent.of("https://bkash-bonus.example/login", links) as QrContent.Link
        assertEquals(LinkVerdict.Danger, l.report.verdict)
    }

    @Test
    fun wifiNetworksAndWeakOnes() {
        val home = QrContent.of("WIFI:T:WPA;S:Rahim\\;Home;P:secret\\:1;;", links) as QrContent.Wifi
        assertEquals("Rahim;Home", home.ssid)
        assertEquals("WPA", home.security)
        assertFalse(home.weak)
        assertTrue((QrContent.of("WIFI:S:Free Cafe;T:nopass;;", links) as QrContent.Wifi).weak)
        assertTrue((QrContent.of("WIFI:S:Old;T:WEP;P:abc;H:true;;", links) as QrContent.Wifi).hidden)
    }

    @Test
    fun smsAndCallsShowTheNumber() {
        val sms = QrContent.of("SMSTO:16216:START 50", links) as QrContent.Action
        assertEquals("sms", sms.kind)
        assertEquals("16216", sms.target)
        assertEquals("START 50", sms.body)
        val sms2 = QrContent.of("sms:+8801700000000?body=hello", links) as QrContent.Action
        assertEquals("+8801700000000", sms2.target)
        assertEquals("hello", sms2.body)
        val call = QrContent.of("tel:*247#", links) as QrContent.Action
        assertEquals("tel", call.kind)
        assertNull(call.body)
    }

    @Test
    fun anythingElseIsShownAsText() {
        assertEquals(QrContent.Text("Table 7"), QrContent.of("  Table 7 ", links))
    }
}
