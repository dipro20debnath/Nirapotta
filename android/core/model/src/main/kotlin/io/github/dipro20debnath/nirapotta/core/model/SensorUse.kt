package io.github.dipro20debnath.nirapotta.core.model

/** What the watch looks at (decision 044). Android tells any app that these are in use, never by whom. */
enum class Sensor { Camera, Microphone }

/** Why an app is named, or why none is. Always shown as "probably": Android does not say it for certain. */
enum class GuessReason {
    /** It was on the screen when the use began, and holds the permission. */
    OnScreen,

    /** Nothing on the screen could have done it, and this is the only app with the permission running a service in the background. */
    InBackground,

    /** Usage Access is on, but no single app fits. */
    Unknown,

    /** Usage Access is off, so there is nothing to go by. */
    NoAccess,
}

data class Guess(val packageName: String?, val reason: GuessReason) {
    init {
        require((packageName != null) == (reason == GuessReason.OnScreen || reason == GuessReason.InBackground))
    }
}

/** @property endMillis null while it is still in use. */
data class SensorUse(val sensor: Sensor, val guess: Guess, val startMillis: Long, val endMillis: Long? = null) {
    val active: Boolean get() = endMillis == null
    val durationMillis: Long? get() = endMillis?.let { (it - startMillis).coerceAtLeast(0) }
}

/**
 * What changed since the last look: at most one notification's worth.
 * @property unseen those of [finished] that ended before they could be reported as started.
 */
data class SensorChanges(val started: List<SensorUse>, val finished: List<SensorUse>, val unseen: List<SensorUse> = emptyList()) {
    val isEmpty: Boolean get() = started.isEmpty() && finished.isEmpty()
}

/**
 * Turns Android's raw "camera/microphone in use, free" signals into uses with a beginning and
 * an end. Signals arrive one by one ([on], [off]); [settle] is called a moment later, so that a
 * video call's camera and microphone are one piece of news, and switching from the front to the
 * back camera (closed, opened again within [REOPEN_MILLIS]) is not news at all.
 * Not thread-safe: call it from one thread.
 */
class SensorTracker {
    private val since = mutableMapOf<Sensor, Long>()
    private val ended = mutableListOf<Triple<Sensor, Long, Long>>()
    private val reported = mutableMapOf<Sensor, SensorUse>()

    val current: List<SensorUse> get() = Sensor.entries.mapNotNull { reported[it] }

    fun on(sensor: Sensor, atMillis: Long) {
        if (sensor in since) return
        val last = ended.lastOrNull { it.first == sensor }
        if (last != null && atMillis - last.third <= REOPEN_MILLIS) {
            ended.remove(last)
            since[sensor] = last.second
        } else {
            since[sensor] = atMillis
        }
    }

    fun off(sensor: Sensor, atMillis: Long) {
        val start = since.remove(sensor) ?: return
        ended += Triple(sensor, start, atMillis)
    }

    /** @param guess asked once per new use; a use keeps the name it began with. */
    fun settle(guess: (Sensor) -> Guess): SensorChanges {
        val unseen = mutableListOf<SensorUse>()
        val finished = ended.map { (sensor, start, end) ->
            val known = reported[sensor]?.takeIf { it.startMillis == start }
            if (known != null) reported.remove(sensor)
            // A use shorter than the wait was never reported as started: still news, once.
            (known ?: SensorUse(sensor, guess(sensor), start)).copy(endMillis = end).also { if (known == null) unseen += it }
        }
        ended.clear()
        val started = Sensor.entries.mapNotNull { sensor ->
            val start = since[sensor] ?: return@mapNotNull null
            if (sensor in reported) return@mapNotNull null
            SensorUse(sensor, guess(sensor), start).also { reported[sensor] = it }
        }
        return SensorChanges(started, finished, unseen)
    }

    companion object {
        const val REOPEN_MILLIS = 2_000L

        /** How long to wait after a signal: long enough to catch the second device of a video call. */
        const val SETTLE_ON_MILLIS = 600L

        /** After "free": long enough to see it opened again. */
        const val SETTLE_OFF_MILLIS = REOPEN_MILLIS + 100
    }
}

/** One entry of Android's usage events (Usage Access), reduced to what the guess needs. */
data class UsageEvent(val packageName: String, val className: String, val kind: Kind, val atMillis: Long) {
    enum class Kind { Resumed, Paused, ServiceStarted, ServiceStopped, DeviceRestarted }
}

/**
 * The most likely app behind a camera or microphone use. Android 9+ blocks both for apps that
 * are neither on the screen nor running a visible foreground service, so only those can be it;
 * and only an app that holds the permission.
 */
object SensorAttribution {
    /**
     * @param events oldest first; null when Usage Access is off.
     * @param holds whether a package has the sensor's permission now.
     * @param ignore never named: Nirapotta itself and the home screen.
     */
    fun guess(events: List<UsageEvent>?, ignore: Set<String>, holds: (String) -> Boolean): Guess {
        if (events == null) return Guess(null, GuessReason.NoAccess)
        val screens = LinkedHashMap<String, String>() // package/class → package, latest last
        val services = LinkedHashMap<String, String>()
        for (e in events) {
            val key = "${e.packageName}/${e.className}"
            when (e.kind) {
                UsageEvent.Kind.Resumed -> { screens.remove(key); screens[key] = e.packageName }
                UsageEvent.Kind.Paused -> screens.remove(key)
                UsageEvent.Kind.ServiceStarted -> services[key] = e.packageName
                UsageEvent.Kind.ServiceStopped -> services.remove(key)
                UsageEvent.Kind.DeviceRestarted -> { screens.clear(); services.clear() }
            }
        }
        fun candidates(all: Collection<String>) = all.toList().asReversed().distinct().filter { it !in ignore && holds(it) }
        candidates(screens.values).firstOrNull()?.let { return Guess(it, GuessReason.OnScreen) }
        candidates(services.values).singleOrNull()?.let { return Guess(it, GuessReason.InBackground) }
        return Guess(null, GuessReason.Unknown)
    }
}

/**
 * Finished uses, kept on the phone for [KEEP_DAYS] days because Android lets no app read its
 * own Privacy Dashboard. One line per use; lines that cannot be read are dropped.
 */
object SensorHistory {
    const val KEEP_DAYS = 7
    const val MAX = 200

    fun add(lines: List<String>, uses: List<SensorUse>, nowMillis: Long): List<String> =
        keep(uses.sortedByDescending { it.endMillis }.map(::encode) + lines, nowMillis)

    fun keep(lines: List<String>, nowMillis: Long): List<String> {
        val from = nowMillis - KEEP_DAYS * 86_400_000L
        return lines.filter { line -> decode(line)?.endMillis?.let { it >= from } == true }.take(MAX)
    }

    fun decode(lines: List<String>): List<SensorUse> = lines.mapNotNull(::decode)

    private fun encode(u: SensorUse) = listOf(u.sensor.name, u.guess.reason.name, u.guess.packageName.orEmpty(), u.startMillis, u.endMillis).joinToString("|")

    private fun decode(line: String): SensorUse? = runCatching {
        val (sensor, reason, pkg, start, end) = line.split("|").also { require(it.size == 5) }
        SensorUse(Sensor.valueOf(sensor), Guess(pkg.ifEmpty { null }, GuessReason.valueOf(reason)), start.toLong(), end.toLong())
    }.getOrNull()
}

/**
 * Android's audio sources (MediaRecorder.AudioSource) that are not somebody recording through
 * the microphone: the phone's own output or call audio, the radio, and the always-on "Ok Google" chip.
 */
object MicrophoneSources {
    private val NOT_THE_MICROPHONE = setOf(
        2, 3, 4, // VOICE_UPLINK, VOICE_DOWNLINK, VOICE_CALL
        8, // REMOTE_SUBMIX: the phone's own sound, as in screen recording
        1997, 1998, 1999, // ECHO_REFERENCE, RADIO_TUNER, HOTWORD
    )

    fun isMicrophone(source: Int): Boolean = source !in NOT_THE_MICROPHONE
}
