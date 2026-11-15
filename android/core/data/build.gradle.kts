// Local persistence. Day 3: user settings and consent (DataStore).
// Day 12 adds the Room + SQLCipher event log here.
plugins {
    alias(libs.plugins.android.library)
}

android {
    namespace = "io.github.dipro20debnath.nirapotta.core.data"
    compileSdk {
        version = release(37) { minorApiLevel = 2 }
    }
    defaultConfig {
        minSdk = 29
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}

dependencies {
    api(project(":core:model"))
    implementation(libs.androidx.datastore.preferences)

    testImplementation(libs.junit)
    testImplementation(libs.kotlinx.coroutines.test)
}
