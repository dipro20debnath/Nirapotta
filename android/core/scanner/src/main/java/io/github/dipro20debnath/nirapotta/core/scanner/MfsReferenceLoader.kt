package io.github.dipro20debnath.nirapotta.core.scanner

import android.content.Context
import io.github.dipro20debnath.nirapotta.core.model.MfsLookalikeDetector
import io.github.dipro20debnath.nirapotta.core.model.MfsReference
import org.json.JSONArray
import org.json.JSONObject

/** Loads data/mfs-apps.json, bundled as an app asset. */
object MfsReferenceLoader {
    const val ASSET = "mfs-apps.json"

    fun load(context: Context): MfsLookalikeDetector = runCatching {
        val root = JSONObject(context.assets.open(ASSET).bufferedReader().use { it.readText() })
        val apps = root.getJSONArray("apps")
        MfsLookalikeDetector(
            (0 until apps.length()).map { i ->
                val a = apps.getJSONObject(i)
                MfsReference(
                    name = a.getString("name"),
                    namesToMatch = a.optJSONArray("namesToMatch").strings(),
                    packageName = a.optString("packageName").takeIf { it.isNotBlank() && it != "null" },
                    certSha256 = a.optJSONArray("certSha256").strings().toSet(),
                )
            },
        )
    }.getOrDefault(MfsLookalikeDetector(emptyList()))

    private fun JSONArray?.strings(): List<String> = if (this == null) emptyList() else (0 until length()).map { getString(it) }
}
