package io.github.dipro20debnath.nirapotta.ui

import android.graphics.Bitmap
import androidx.compose.ui.semantics.SemanticsActions
import androidx.compose.ui.semantics.SemanticsNode
import androidx.compose.ui.semantics.SemanticsProperties
import androidx.compose.ui.semantics.getOrNull
import androidx.compose.ui.text.TextLayoutResult
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Density
import kotlin.math.max
import kotlin.math.min
import kotlin.math.pow

/**
 * Day 23: the accessibility rules of Google's Accessibility Test Framework (ATF), applied to
 * Compose's semantics tree, the tree TalkBack reads. ATF itself cannot see Compose content when
 * run on the JVM ("Composable content is not evaluated in this environment"), so these are
 * written out here and proved by [A11yCheckerSelfTest] on a screen built to break each one.
 *
 *  - touch-target: anything that can be tapped has a 48 x 48 dp touch area (ATF
 *    TouchTargetSizeCheck, Material) and looks at least 24 x 24 dp (WCAG 2.5.8);
 *  - no-label: anything that can be tapped or typed into says what it is (SpeakableTextPresentCheck);
 *  - clipped-text: no text is cut off, which large text (200%) tends to cause;
 *  - contrast: text against what is behind it, measured on the rendered screen like ATF's
 *    TextContrastCheck: 4.5:1, or 3:1 for large text (18 sp, or 14 sp bold) (WCAG 1.4.3);
 *  - heading: each screen has a heading, so TalkBack users can jump to it;
 *  - unreachable: anything beyond the edge of the screen can be scrolled to, and a scrolling
 *    area is at least 160 dp tall (on a small phone at 200%, pinned buttons can squeeze it).
 */
object A11yRules {
    data class Problem(val rule: String, val where: String, val detail: String) {
        override fun toString() = "$rule: $where ($detail)"
    }

    const val MIN_TOUCH_DP = 48f
    const val MIN_VISIBLE_DP = 24f
    const val MIN_CONTRAST = 4.5
    const val MIN_CONTRAST_LARGE = 3.0
    const val MIN_SCROLL_DP = 160f

    /**
     * @param merged the merged tree (what TalkBack focuses), @param unmerged every text on its own,
     * @param screen the rendered screen, for contrast, @param fontScale the system text size,
     * @param tallWindow true when the test window holds the whole screen, so nothing may be cut off.
     */
    fun check(merged: SemanticsNode, unmerged: SemanticsNode, density: Density, screen: Bitmap?, fontScale: Float, tallWindow: Boolean = true): List<Problem> {
        val problems = mutableListOf<Problem>()
        val all = merged.flatten()
        for (n in all) {
            val range = n.config.getOrNull(SemanticsProperties.VerticalScrollAxisRange) ?: continue
            val h = n.boundsInRoot.height / density.density
            if (range.maxValue() > 0f && h < MIN_SCROLL_DP) problems += Problem("unreachable", "scrolling area", "only %.0f dp tall".format(h))
        }
        for (n in all) {
            val c = n.config
            val tappable = SemanticsActions.OnClick in c || SemanticsProperties.ToggleableState in c
            val editable = SemanticsProperties.EditableText in c
            if (!tappable && !editable) continue
            // Only what is fully on the screen can be measured. Off it, it must be in something
            // that scrolls; in a window tall enough for the whole screen, nothing should be.
            if (!onScreen(n)) {
                when {
                    !scrolls(n) -> problems += Problem("unreachable", describe(n), "off the screen and cannot be scrolled to")
                    tallWindow -> problems += Problem("off-screen", describe(n), "make the test window taller")
                }
                continue
            }
            val label = label(n)
            if (label.isBlank()) problems += Problem("no-label", describe(n), "tappable or editable with nothing to read out")
            // Touch area (Compose widens small targets, Material adds a 48 dp area around a 40 dp
            // button; TalkBack reports this area) and what the eye sees (WCAG 2.5.8: 24 dp).
            val tw = n.touchBoundsInRoot.width / density.density
            val th = n.touchBoundsInRoot.height / density.density
            val vw = n.boundsInRoot.width / density.density
            val vh = n.boundsInRoot.height / density.density
            if (tw + 0.5f < MIN_TOUCH_DP || th + 0.5f < MIN_TOUCH_DP || vw + 0.5f < MIN_VISIBLE_DP || vh + 0.5f < MIN_VISIBLE_DP) {
                problems += Problem("touch-target", describe(n), "touch %.0f x %.0f dp, visible %.0f x %.0f dp".format(tw, th, vw, vh))
            }
        }
        if (all.none { SemanticsProperties.Heading in it.config }) problems += Problem("heading", "screen", "no heading")

        for (n in unmerged.flatten()) {
            val layout = textLayout(n) ?: continue
            if (!onScreen(n)) {
                if (!scrolls(n)) problems += Problem("unreachable", describe(n), "text off the screen and cannot be scrolled to")
                continue
            }
            // More lines than it may have (cut or "…"), or taller than its box. Not width: the
            // layout semantics hands back is measured against the full width, so that flag lies.
            if (layout.multiParagraph.didExceedMaxLines || layout.didOverflowHeight) {
                problems += Problem("clipped-text", describe(n), "text does not fit its box")
            }
            if (screen != null) contrastProblem(n, layout, screen, fontScale)?.let { problems += it }
        }
        return problems
    }

    private fun contrastProblem(n: SemanticsNode, layout: TextLayoutResult, screen: Bitmap, fontScale: Float): Problem? {
        val b = n.boundsInRoot
        val left = b.left.toInt().coerceIn(0, screen.width - 1)
        val top = b.top.toInt().coerceIn(0, screen.height - 1)
        val right = b.right.toInt().coerceIn(left + 1, screen.width)
        val bottom = b.bottom.toInt().coerceIn(top + 1, screen.height)
        if (right - left < 4 || bottom - top < 4) return null
        val counts = HashMap<Int, Int>()
        for (y in top until bottom) for (x in left until right) {
            val p = screen.getPixel(x, y) or 0xFF000000.toInt()
            counts[p] = (counts[p] ?: 0) + 1
        }
        // What is behind the text is the most common colour; the text itself is the colour that
        // differs most from it (glyph edges are blended, their cores are the real colour).
        val background = counts.maxBy { it.value }.key
        val foreground = counts.keys.maxBy { contrast(it, background) }
        val ratio = contrast(foreground, background)
        val style = layout.layoutInput.style
        val sp = style.fontSize.value * fontScale
        val bold = (style.fontWeight ?: FontWeight.Normal) >= FontWeight.Bold
        val large = sp >= 18f || (bold && sp >= 14f)
        val minimum = if (large) MIN_CONTRAST_LARGE else MIN_CONTRAST
        return if (ratio + 0.05 < minimum) {
            Problem("contrast", describe(n), "%.2f:1, needs %.1f:1 (#%06X on #%06X)".format(ratio, minimum, foreground and 0xFFFFFF, background and 0xFFFFFF))
        } else null
    }

    private fun textLayout(n: SemanticsNode): TextLayoutResult? {
        val get = n.config.getOrNull(SemanticsActions.GetTextLayoutResult) ?: return null
        val out = mutableListOf<TextLayoutResult>()
        get.action?.invoke(out)
        return out.firstOrNull()
    }

    private fun label(n: SemanticsNode): String {
        val c = n.config
        return listOfNotNull(
            c.getOrNull(SemanticsProperties.ContentDescription)?.joinToString(" "),
            c.getOrNull(SemanticsProperties.Text)?.joinToString(" ") { it.text },
            c.getOrNull(SemanticsProperties.StateDescription),
        ).joinToString(" ")
    }

    private fun describe(n: SemanticsNode): String {
        val text = label(n).ifBlank { n.config.getOrNull(SemanticsProperties.EditableText)?.text.orEmpty() }
        return if (text.isBlank()) "node #${n.id}" else "\"${text.take(50)}\""
    }

    private fun onScreen(n: SemanticsNode) = n.boundsInRoot.height + 1f >= n.size.height && n.boundsInRoot.width + 1f >= n.size.width

    private fun scrolls(n: SemanticsNode): Boolean {
        var p = n.parent
        while (p != null) {
            if (SemanticsProperties.VerticalScrollAxisRange in p.config) return true
            p = p.parent
        }
        return false
    }

    private fun SemanticsNode.flatten(): List<SemanticsNode> = listOf(this) + children.flatMap { it.flatten() }

    /** WCAG relative luminance contrast of two ARGB colours. */
    fun contrast(a: Int, b: Int): Double {
        val la = luminance(a)
        val lb = luminance(b)
        return (max(la, lb) + 0.05) / (min(la, lb) + 0.05)
    }

    private fun luminance(argb: Int): Double {
        fun channel(v: Int): Double {
            val s = v / 255.0
            return if (s <= 0.04045) s / 12.92 else ((s + 0.055) / 1.055).pow(2.4)
        }
        return 0.2126 * channel((argb shr 16) and 0xFF) + 0.7152 * channel((argb shr 8) and 0xFF) + 0.0722 * channel(argb and 0xFF)
    }
}
