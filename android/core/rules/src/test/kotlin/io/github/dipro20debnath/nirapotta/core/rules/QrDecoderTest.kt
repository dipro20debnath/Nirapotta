package io.github.dipro20debnath.nirapotta.core.rules

import com.google.zxing.BarcodeFormat
import com.google.zxing.EncodeHintType
import com.google.zxing.qrcode.QRCodeWriter
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class QrDecoderTest {
    /** A QR code drawn as ARGB pixels, like a screenshot, with a margin around it. */
    private fun picture(text: String, scale: Int = 6, invert: Boolean = false): Triple<Int, Int, IntArray> {
        val m = QRCodeWriter().encode(text, BarcodeFormat.QR_CODE, 0, 0, mapOf(EncodeHintType.CHARACTER_SET to "UTF-8", EncodeHintType.MARGIN to 4))
        val w = m.width * scale
        val h = m.height * scale
        val dark = if (invert) 0xFFFFFFFF.toInt() else 0xFF000000.toInt()
        val light = if (invert) 0xFF000000.toInt() else 0xFFFFFFFF.toInt()
        val px = IntArray(w * h) { i -> if (m[(i % w) / scale, (i / w) / scale]) dark else light }
        return Triple(w, h, px)
    }

    @Test
    fun readsALinkBack() {
        val (w, h, px) = picture("https://bkash-bonus.example/login")
        assertEquals("https://bkash-bonus.example/login", QrDecoder.decode(w, h, px))
    }

    @Test
    fun readsBengaliAndAPaymentCode() {
        val payment = "00020101021226320013bd.example.qr0111017000000005204599953030505406250.005802BD5911Rahim Store6005Dhaka63048303"
        for (text in listOf("বৃত্তির আবেদন: https://scholarship-2026-bd.example/apply", payment)) {
            val (w, h, px) = picture(text)
            assertEquals(text, QrDecoder.decode(w, h, px))
        }
    }

    @Test
    fun readsLightOnDark() {
        val (w, h, px) = picture("WIFI:S:Cafe;T:nopass;;", invert = true)
        assertEquals("WIFI:S:Cafe;T:nopass;;", QrDecoder.decode(w, h, px))
    }

    @Test
    fun aPictureWithoutACodeIsNull() {
        assertNull(QrDecoder.decode(200, 200, IntArray(200 * 200) { 0xFFFFFFFF.toInt() }))
    }
}
