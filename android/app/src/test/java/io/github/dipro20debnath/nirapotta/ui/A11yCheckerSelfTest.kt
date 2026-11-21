package io.github.dipro20debnath.nirapotta.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.material3.Button
import androidx.compose.material3.Text
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import org.junit.Assert.assertEquals
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.GraphicsMode

/** The accessibility rules must catch a screen built to break each of them, and pass a good one. */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
class A11yCheckerSelfTest {
    val compose = TestActivity.rule()

    @get:Rule val rules = TestActivity.around(compose)

    @Test
    fun badScreenIsCaught() {
        compose.setContent {
            Column(Modifier.background(Color.White)) {
                Box(Modifier.size(20.dp).background(Color.Gray).clickable { })
                Text("faint grey text", color = Color(0xFFBBBBBB), fontSize = 14.sp)
                Text("a sentence far too long for its box", maxLines = 1, softWrap = false, overflow = TextOverflow.Clip, modifier = Modifier.width(40.dp))
            }
        }
        val rules = A11yScreens.problems(compose).map { it.rule }.toSet()
        assertEquals(setOf("no-label", "touch-target", "contrast", "clipped-text", "heading"), rules)
    }

    @Test
    fun buttonOffTheScreenWithoutScrollingIsCaught() {
        compose.setContent {
            Column(Modifier.background(Color.White)) {
                Text("Title", color = Color.Black, fontSize = 22.sp, modifier = Modifier.semantics { heading() })
                Spacer(Modifier.height(2000.dp))
                Button(onClick = {}) { Text("Agree") }
            }
        }
        val problems = A11yScreens.problems(compose, tallWindow = false)
        assertEquals(listOf("unreachable"), problems.map { it.rule }.distinct())
    }

    @Test
    fun goodScreenPasses() {
        compose.setContent {
            Column(Modifier.background(Color.White)) {
                Text("Title", color = Color.Black, fontSize = 22.sp, modifier = Modifier.semantics { heading() })
                Text("Readable text", color = Color(0xFF333333), fontSize = 14.sp)
                Button(onClick = {}) { Text("Scan now") }
            }
        }
        assertEquals(emptyList<A11yRules.Problem>(), A11yScreens.problems(compose))
    }
}
