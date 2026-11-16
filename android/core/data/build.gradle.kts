// Local persistence: user settings and consent (DataStore, day 3) and the hash-chained
// event log (a JSON-lines file in app-private storage, day 12; docs/DECISIONS.md 020).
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
    implementation(libs.kotlinx.serialization.json)

    testImplementation(libs.junit)
    testImplementation(libs.kotlinx.coroutines.test)
}
