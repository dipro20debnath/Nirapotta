// Harmless test fixtures, never published anywhere; CI attaches them as test artifacts.
//  - fakemfs (Day 8): only a bKash-like name, so Nirapotta should call it a possible fake.
//  - riskyaccess (Day 24): an accessibility service that does nothing, the shape of the
//    SikkahBot-style apps that ask for Accessibility. Once the tester (or CI) turns it on,
//    Nirapotta should raise AND-004. It reads nothing, taps nothing and has no permissions.
//  - sensoruse (decision 044): opens the camera and microphone for a few seconds, keeping nothing,
//    so that the watch has something real to report.
//  - datause (decision 045): sends and receives a known amount, only with the computer running the emulator.
plugins {
    alias(libs.plugins.android.application)
}

android {
    namespace = "io.github.dipro20debnath.nirapotta.testfixture"
    compileSdk {
        version = release(37) { minorApiLevel = 2 }
    }
    defaultConfig {
        applicationId = "io.github.dipro20debnath.nirapotta.testfixture"
        minSdk = 29
        targetSdk = 36
        versionCode = 1
        versionName = "1.0-test"
    }
    flavorDimensions += "fixture"
    productFlavors {
        create("fakemfs") { applicationIdSuffix = ".fakemfs" }
        create("riskyaccess") { applicationIdSuffix = ".riskyaccess" }
        create("sensoruse") { applicationIdSuffix = ".sensoruse" }
        create("datause") { applicationIdSuffix = ".datause" }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}
