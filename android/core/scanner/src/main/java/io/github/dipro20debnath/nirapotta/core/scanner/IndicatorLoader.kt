package io.github.dipro20debnath.nirapotta.core.scanner

import android.content.Context
import io.github.dipro20debnath.nirapotta.core.model.IocEntry
import io.github.dipro20debnath.nirapotta.core.model.StalkerwareIndicators
import org.json.JSONArray
import org.json.JSONObject

/**
 * Loads data/stalkerware-iocs.json, bundled as an app asset (Echap, CC BY 4.0).
 * The list ships inside the APK, so checking it needs no network.
 */
object IndicatorLoader {
    const val ASSET = "stalkerware-iocs.json"

    fun load(context: Context): StalkerwareIndicators = runCatching {
        val json = context.assets.open(ASSET).bufferedReader().use { it.readText() }
        parse(JSONObject(json))
    }.getOrDefault(StalkerwareIndicators.EMPTY)

    private fun parse(root: JSONObject): StalkerwareIndicators {
        val entries = root.getJSONArray("entries")
        return StalkerwareIndicators(
            (0 until entries.length()).map { i ->
                val e = entries.getJSONObject(i)
                IocEntry(
                    name = e.getString("name"),
                    type = e.optString("type", "stalkerware"),
                    packages = e.optJSONArray("packages").strings(),
                    certSha1 = e.optJSONArray("certSha1").strings(),
                )
            },
        )
    }

    private fun JSONArray?.strings(): Set<String> = if (this == null) emptySet() else (0 until length()).map { getString(it) }.toSet()
}
