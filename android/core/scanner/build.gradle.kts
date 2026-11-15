// Reads facts from the phone: installed apps, where they came from, who signed them.
// Read-only. The rules that judge these facts live in :core:rules (Day 6).
plugins {
    alias(libs.plugins.android.library)
}

android {
    namespace = "io.github.dipro20debnath.nirapotta.core.scanner"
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
    implementation(libs.androidx.core.ktx)
    testImplementation(libs.junit)
}
