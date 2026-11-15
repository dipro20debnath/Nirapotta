package io.github.dipro20debnath.nirapotta.core.model

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class CapabilityRulesTest {
    @Test
    fun grantedSmsPermissionIsGranted() {
        val caps = CapabilityRules.fromPermissions(mapOf(CapabilityRules.RECEIVE_SMS to true, CapabilityRules.READ_SMS to false), null)
        assertEquals(setOf(CapabilityGrant(Capability.Sms, true)), caps)
    }

    @Test
    fun declaredButDeniedSmsIsOnlyRequested() {
        val caps = CapabilityRules.fromPermissions(mapOf(CapabilityRules.READ_SMS to false), null)
        assertEquals(setOf(CapabilityGrant(Capability.Sms, false)), caps)
    }

    @Test
    fun overlayIsGrantedOnlyWhenAppOpsConfirms() {
        val declared = mapOf(CapabilityRules.SYSTEM_ALERT_WINDOW to true)
        assertEquals(setOf(CapabilityGrant(Capability.Overlay, false)), CapabilityRules.fromPermissions(declared, null))
        assertEquals(setOf(CapabilityGrant(Capability.Overlay, true)), CapabilityRules.fromPermissions(declared, true))
    }

    @Test
    fun ordinaryPermissionsAddNothing() {
        assertTrue(CapabilityRules.fromPermissions(mapOf("android.permission.INTERNET" to true), null).isEmpty())
    }
}
