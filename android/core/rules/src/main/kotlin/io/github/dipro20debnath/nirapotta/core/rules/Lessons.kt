package io.github.dipro20debnath.nirapotta.core.rules

import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json

/** One short safety lesson (data/lessons/lessons.json), shown as the tip of the day. */
@Serializable
data class Lesson(val id: String, val title: LocalizedText, val body: LocalizedText)

@Serializable
data class LessonBook(val lessons: List<Lesson>) {
    /** The same tip all day, the next one tomorrow; [offset] steps through them on "next tip". */
    fun forDay(epochDay: Long, offset: Int = 0): Lesson = lessons[Math.floorMod(epochDay + offset, lessons.size.toLong()).toInt()]

    companion object {
        private val json = Json { ignoreUnknownKeys = true }
        fun parse(text: String): LessonBook = json.decodeFromString(serializer(), text)
    }
}
