package io.github.dipro20debnath.nirapotta.core.rules

/**
 * What a scanned QR code holds, so the app can say it in words before anything is opened (day 18).
 * Fake QR stickers ("quishing") send people to phishing pages, to a scammer's payment account,
 * or start a premium SMS. Pure: the app passes the scanner's raw text.
 */
sealed interface QrContent {
    /** A web address (or text containing one), judged by the link checker. */
    data class Link(val report: LinkReport) : QrContent

    /**
     * A merchant-presented payment QR in the EMVCo format that Bangla QR uses. [checksumOk] false
     * means the code was damaged or edited by hand (e.g. a sticker with a changed account).
     */
    data class Payment(
        val merchantName: String?,
        val city: String?,
        val amount: String?,
        val currency: String?,
        val checksumOk: Boolean,
    ) : QrContent

    /** A Wi-Fi login. [weak] for an open network or the long-broken WEP. */
    data class Wifi(val ssid: String, val security: String, val hidden: Boolean) : QrContent {
        val weak: Boolean get() = security.isEmpty() || security.equals("nopass", ignoreCase = true) || security.equals("WEP", ignoreCase = true)
    }

    /** Starts a call or a text message: check the number before sending (premium SMS scams). */
    data class Action(val kind: String, val target: String, val body: String?) : QrContent

    data class Text(val text: String) : QrContent

    companion object {
        fun of(raw: String, links: LinkChecker): QrContent {
            val text = raw.trim()
            return when {
                text.startsWith("000201") -> emv(text)
                text.startsWith("WIFI:", ignoreCase = true) -> wifi(text)
                text.startsWith("tel:", ignoreCase = true) -> Action("tel", text.substring(4), null)
                text.startsWith("smsto:", ignoreCase = true) || text.startsWith("sms:", ignoreCase = true) -> sms(text)
                else -> links.check(text).let { if (it.verdict == LinkVerdict.NotALink) Text(text) else Link(it) }
            }
        }

        /** EMVCo merchant-presented QR: two-digit tag, two-digit length, value; tag 63 is a CRC. */
        fun emv(text: String): QrContent {
            val fields = mutableMapOf<String, String>()
            var i = 0
            var crcOk = false
            while (i + 4 <= text.length) {
                val tag = text.substring(i, i + 2)
                val len = text.substring(i + 2, i + 4).toIntOrNull() ?: break
                if (i + 4 + len > text.length) break
                val value = text.substring(i + 4, i + 4 + len)
                if (tag == "63") {
                    // The CRC covers everything before its value, including "6304".
                    crcOk = len == 4 && i + 8 == text.length && value.equals(crc16(text.substring(0, i + 4)), ignoreCase = true)
                    break
                }
                fields[tag] = value
                i += 4 + len
            }
            return Payment(fields["59"], fields["60"], fields["54"], fields["53"]?.let(::currencyName), crcOk)
        }

        /** CRC-16/CCITT-FALSE (poly 0x1021, start 0xFFFF), as EMVCo QR specifies; four hex digits. */
        fun crc16(data: String): String {
            var crc = 0xFFFF
            for (b in data.toByteArray(Charsets.UTF_8)) {
                crc = crc xor ((b.toInt() and 0xFF) shl 8)
                repeat(8) { crc = if (crc and 0x8000 != 0) (crc shl 1) xor 0x1021 else crc shl 1 }
                crc = crc and 0xFFFF
            }
            return "%04X".format(crc)
        }

        private fun currencyName(code: String) = when (code) {
            "050" -> "BDT"
            "840" -> "USD"
            else -> code
        }

        /** WIFI:T:WPA;S:name;P:pass;H:true;;  with \ escaping ; , : and \. */
        private fun wifi(text: String): QrContent {
            val fields = mutableMapOf<String, String>()
            val body = text.substring(5)
            val current = StringBuilder()
            var key: String? = null
            var escaped = false
            for (c in body) {
                when {
                    escaped -> { current.append(c); escaped = false }
                    c == '\\' -> escaped = true
                    c == ':' && key == null -> { key = current.toString().uppercase(); current.clear() }
                    c == ';' -> { key?.let { fields[it] = current.toString() }; key = null; current.clear() }
                    else -> current.append(c)
                }
            }
            return Wifi(fields["S"].orEmpty(), fields["T"].orEmpty(), fields["H"].equals("true", ignoreCase = true))
        }

        /** sms:+880...?body=...  or  SMSTO:number:message */
        private fun sms(text: String): QrContent {
            val rest = text.substringAfter(':')
            return if (text.startsWith("smsto:", ignoreCase = true)) {
                Action("sms", rest.substringBefore(':'), rest.substringAfter(':', "").ifEmpty { null })
            } else {
                Action("sms", rest.substringBefore('?'), rest.substringAfter("body=", "").substringBefore('&').ifEmpty { null })
            }
        }
    }
}
