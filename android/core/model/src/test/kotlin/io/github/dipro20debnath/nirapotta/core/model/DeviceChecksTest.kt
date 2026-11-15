package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test
import java.time.LocalDate

class DeviceChecksTest {
    private val today = LocalDate.of(2026, 11, 15)
    private val healthy = DeviceFacts(screenLockSecure = true, securityPatch = "2026-10-05", developerOptions = false, usbDebugging = false)

    @Test
    fun healthyPhoneHasNoFlags() = assertEquals(emptySet<String>(), DeviceChecks.flags(healthy, today))

    @Test
    fun noScreenLock() = assertEquals(setOf(DeviceChecks.NO_SCREEN_LOCK), DeviceChecks.flags(healthy.copy(screenLockSecure = false), today))

    @Test
    fun patchAgeBands() {
        assertEquals(setOf(DeviceChecks.PATCH_OLD), DeviceChecks.flags(healthy.copy(securityPatch = "2026-07-01"), today))
        assertEquals(setOf(DeviceChecks.PATCH_VERY_OLD), DeviceChecks.flags(healthy.copy(securityPatch = "2025-06-05"), today))
        assertEquals(emptySet<String>(), DeviceChecks.flags(healthy.copy(securityPatch = "2026-08-20"), today))
    }

    @Test
    fun unparseablePatchIsIgnored() {
        assertNull(DeviceChecks.patchAgeDays("unknown", today))
        assertEquals(emptySet<String>(), DeviceChecks.flags(healthy.copy(securityPatch = ""), today))
    }

    @Test
    fun usbDebuggingOutranksDeveloperOptions() {
        assertEquals(setOf(DeviceChecks.USB_DEBUGGING), DeviceChecks.flags(healthy.copy(developerOptions = true, usbDebugging = true), today))
        assertEquals(setOf(DeviceChecks.DEVELOPER_OPTIONS), DeviceChecks.flags(healthy.copy(developerOptions = true), today))
    }

    @Test
    fun rootSigns() {
        assertEquals(setOf(DeviceChecks.ROOT_SIGNS), DeviceChecks.flags(healthy.copy(rootManagers = listOf("com.topjohnwu.magisk")), today))
        assertEquals(setOf(DeviceChecks.ROOT_SIGNS), DeviceChecks.flags(healthy.copy(suPaths = listOf("/system/xbin/su"), testKeys = true), today))
        assertEquals(setOf(DeviceChecks.TEST_KEYS), DeviceChecks.flags(healthy.copy(testKeys = true), today))
    }
}
