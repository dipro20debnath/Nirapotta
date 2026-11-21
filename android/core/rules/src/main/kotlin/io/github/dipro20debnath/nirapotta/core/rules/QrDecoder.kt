package io.github.dipro20debnath.nirapotta.core.rules

import com.google.zxing.BarcodeFormat
import com.google.zxing.BinaryBitmap
import com.google.zxing.ChecksumException
import com.google.zxing.DecodeHintType
import com.google.zxing.FormatException
import com.google.zxing.NotFoundException
import com.google.zxing.RGBLuminanceSource
import com.google.zxing.common.HybridBinarizer
import com.google.zxing.qrcode.QRCodeReader

/**
 * Reads a QR code from a picture (a screenshot, a photo of a sticker) with ZXing core: pure Java,
 * on the phone, no network and no permission. The app passes the picture's pixels.
 */
object QrDecoder {
    private val hints = mapOf(
        DecodeHintType.POSSIBLE_FORMATS to listOf(BarcodeFormat.QR_CODE),
        DecodeHintType.TRY_HARDER to true,
        DecodeHintType.CHARACTER_SET to "UTF-8",
    )

    /** [argb] as Android's Bitmap.getPixels gives it; null when no readable QR code is in the picture. */
    fun decode(width: Int, height: Int, argb: IntArray): String? {
        val source = RGBLuminanceSource(width, height, argb)
        // Also light-on-dark codes, which some stickers and screenshots use.
        for (s in listOf(source, source.invert())) {
            try {
                return QRCodeReader().decode(BinaryBitmap(HybridBinarizer(s)), hints).text
            } catch (_: NotFoundException) {
            } catch (_: ChecksumException) {
            } catch (_: FormatException) {
            }
        }
        return null
    }
}
