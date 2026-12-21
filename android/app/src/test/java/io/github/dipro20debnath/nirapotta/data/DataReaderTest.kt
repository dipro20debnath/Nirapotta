package io.github.dipro20debnath.nirapotta.data

import android.content.pm.ApplicationInfo
import android.content.pm.PackageInfo
import androidx.test.core.app.ApplicationProvider
import io.github.dipro20debnath.nirapotta.R
import io.github.dipro20debnath.nirapotta.core.model.AppData
import io.github.dipro20debnath.nirapotta.core.model.DataPeriod
import io.github.dipro20debnath.nirapotta.core.model.DataUse
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf

/** Decision 045: the names behind Android's numbers, and no crash when Android gives no count. */
@RunWith(RobolectricTestRunner::class)
class DataReaderTest {
    private val app = ApplicationProvider.getApplicationContext<android.app.Application>()
    private val reader = DataReader(app)

    private fun install(name: String, label: String, uid: Int) {
        val info = PackageInfo().apply {
            packageName = name
            applicationInfo = ApplicationInfo().apply {
                packageName = name
                nonLocalizedLabel = label
                this.uid = uid
            }
        }
        shadowOf(app.packageManager).installPackage(info)
        shadowOf(app.packageManager).setPackagesForUid(uid, *(app.packageManager.getPackagesForUid(uid).orEmpty().toSet() + name).toTypedArray())
    }

    private fun row(uid: Int) = reader.rows(listOf(AppData(uid, 1, 1, 1, 1))).single()

    /** Robolectric's Android has no count to give, and answers null as a real one may. */
    @Test
    fun noCountIsNotACrash() = assertNull(reader.read(DataPeriod.Today))

    @Test
    fun namesAppsAndWhatIsNotAnApp() {
        install("com.example.chat", "Chat", 10_201)
        assertEquals("Chat", row(10_201).label)
        assertEquals("com.example.chat", row(10_201).packageName)
        for ((uid, text) in listOf(DataUse.SYSTEM to R.string.data_system, DataUse.REMOVED to R.string.data_removed, DataUse.HOTSPOT to R.string.data_hotspot, 19_999 to R.string.data_unknown)) {
            assertEquals(app.getString(text), row(uid).label)
            assertNull(row(uid).packageName)
        }
    }

    @Test
    fun appsThatShareANumberAreSaidToBeCountedTogether() {
        install("com.example.one", "One", 10_202)
        install("com.example.two", "Two", 10_202)
        assertEquals(app.getString(R.string.data_shared, "One", 1), row(10_202).label)
    }
}
