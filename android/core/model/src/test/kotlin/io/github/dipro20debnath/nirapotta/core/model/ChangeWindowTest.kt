package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Test

class ChangeWindowTest {
    private val lastCheck = 1_000_000_000L

    @Test
    fun newAndUpdatedAppsAreFound() {
        val stamps = listOf(
            PackageStamp("old.app", 10, 10),
            PackageStamp("new.app", lastCheck + 5_000, lastCheck + 5_000),
            PackageStamp("updated.app", 10, lastCheck + 60_000),
        )
        assertEquals(setOf("new.app", "updated.app"), ChangeWindow.changedSince(stamps, lastCheck))
    }

    @Test
    fun overlapCoversAppsInstalledJustBeforeTheLastRun() {
        val justBefore = PackageStamp("edge.app", lastCheck - 30_000, lastCheck - 30_000)
        assertEquals(setOf("edge.app"), ChangeWindow.changedSince(listOf(justBefore), lastCheck))
    }
}
