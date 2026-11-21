package io.github.dipro20debnath.nirapotta.core.rules

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class LessonsTest {
    private val book = LessonBook.parse(File(System.getProperty("lessons")).readText())

    @Test
    fun tenLessonsInBothLanguages() {
        assertEquals(10, book.lessons.size)
        assertEquals(10, book.lessons.map { it.id }.toSet().size)
        for (l in book.lessons) {
            assertTrue(l.id, l.title.bn.isNotBlank() && l.title.en.isNotBlank() && l.body.bn.isNotBlank() && l.body.en.isNotBlank())
        }
    }

    @Test
    fun oneTipADayThenTheNext() {
        assertEquals(book.forDay(20_000), book.forDay(20_000))
        assertNotEquals(book.forDay(20_000), book.forDay(20_001))
        assertEquals(book.forDay(20_000), book.forDay(20_010))
        assertEquals(book.forDay(20_001), book.forDay(20_000, offset = 1))
        assertEquals(book.forDay(0, offset = -1), book.lessons.last())
    }
}
