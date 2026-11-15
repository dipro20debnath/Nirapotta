// Harmless test fixture for the fake-MFS detector (Day 8). It does nothing except
// show a notice; its only purpose is a bKash-like name so Nirapotta should flag it.
// Never published anywhere; CI attaches it as a separate test artifact.
plugins {
    alias(libs.plugins.android.application)
}

android {
    namespace = "io.github.dipro20debnath.nirapotta.testfixture"
    compileSdk {
        version = release(37) { minorApiLevel = 2 }
    }
    defaultConfig {
        applicationId = "io.github.dipro20debnath.nirapotta.testfixture.fakemfs"
        minSdk = 29
        targetSdk = 36
        versionCode = 1
        versionName = "1.0-test"
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}
