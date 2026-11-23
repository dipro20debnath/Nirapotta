import java.util.Properties

plugins {
    alias(libs.plugins.android.application)
    alias(libs.plugins.kotlin.compose)
}

/**
 * Release signing (docs/RELEASE.md). The upload key never enters the repository: it comes
 * from environment variables (CI secrets) or from android/signing.properties (gitignored)
 * on the maintainer's computer. Without it, release builds are unsigned, except that CI can
 * pass -Pnirapotta.testRelease=true to sign one with the debug key for testing on a phone.
 */
val signing: Map<String, String> = run {
    val file = rootProject.file("signing.properties")
    val fromFile = Properties().apply { if (file.exists()) file.inputStream().use(::load) }
    listOf("storeFile", "storePassword", "keyAlias", "keyPassword").associateWith { key ->
        System.getenv("NIRAPOTTA_UPLOAD_" + key.replace(Regex("([A-Z])"), "_$1").uppercase()) ?: fromFile.getProperty(key) ?: ""
    }
}
val hasUploadKey = signing.values.all { it.isNotBlank() }

// Day 23: Robolectric needs Android's own classes (android-all) to run the screen tests. Gradle
// fetches the jar like any dependency, and Robolectric runs offline, so tests never download at
// run time. The version (libs.versions.toml) is the one Robolectric asks for with SDK 36.
val robolectricAndroidAll: Configuration by configurations.creating
dependencies { robolectricAndroidAll(libs.robolectric.android.all) }
val robolectricJars = tasks.register<Sync>("robolectricJars") {
    from(robolectricAndroidAll)
    into(layout.buildDirectory.dir("robolectric-jars"))
}
val testRelease = providers.gradleProperty("nirapotta.testRelease").orNull == "true"

android {
    namespace = "io.github.dipro20debnath.nirapotta"
    // Latest AndroidX needs Android 17 APIs (37.2) to compile; this does not change runtime behaviour.
    compileSdk {
        version = release(37) { minorApiLevel = 2 }
    }

    defaultConfig {
        applicationId = "io.github.dipro20debnath.nirapotta"
        minSdk = 29 // Android 10: the oldest version in the plan's test matrix
        targetSdk = 36 // required by Google Play for new apps and updates since 31 Aug 2026
        // Play needs a larger versionCode for every upload: CI passes its run number.
        versionCode = providers.gradleProperty("nirapotta.versionCode").orNull?.toInt() ?: 1
        versionName = "1.0.0"
        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
    }

    signingConfigs {
        if (hasUploadKey) {
            create("upload") {
                storeFile = file(signing.getValue("storeFile"))
                storePassword = signing.getValue("storePassword")
                keyAlias = signing.getValue("keyAlias")
                keyPassword = signing.getValue("keyPassword")
            }
        }
    }

    buildTypes {
        release {
            signingConfig = when {
                hasUploadKey -> signingConfigs.getByName("upload")
                testRelease -> signingConfigs.getByName("debug")
                else -> null
            }
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
        }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    buildFeatures {
        compose = true
    }
    sourceSets {
        // Reference data shared with the rest of the repo: stalkerware IOCs (Echap, CC BY 4.0), MFS apps.
        getByName("main").assets.srcDir(rootProject.file("../data"))
    }
    testOptions {
        unitTests {
            // Robolectric reads the real resources and assets (rules, lessons) like the app does.
            isIncludeAndroidResources = true
            all { test ->
                test.dependsOn(robolectricJars)
                test.systemProperty("robolectric.offline", "true")
                // Android 16's shared memory setup reaches into the JDK (Robolectric's own advice).
                test.jvmArgs("--add-opens=java.base/jdk.internal.access=ALL-UNNAMED", "--add-opens=java.base/java.io=ALL-UNNAMED")
                test.systemProperty("robolectric.dependency.dir", layout.buildDirectory.dir("robolectric-jars").get().asFile.path)
                // Screenshots go to build/outputs/roborazzi for review (docs/A11Y_REPORT.md).
                test.systemProperty("roborazzi.test.record", "true")
                test.systemProperty("roborazzi.output.dir", layout.buildDirectory.dir("outputs/roborazzi").get().asFile.path)
                // Day 27: with -PstoreAssets, StoreAssetsTest writes the store images into
                // fastlane/metadata/android (otherwise it only renders and checks them).
                if (providers.gradleProperty("storeAssets").isPresent) {
                    test.systemProperty("store.assets.dir", rootProject.file("../fastlane/metadata/android").path)
                    test.outputs.upToDateWhen { false }
                }
            }
        }
    }
    androidResources {
        generateLocaleConfig = true
        localeFilters += listOf("en", "bn")
    }
}

dependencies {
    implementation(project(":core:model"))
    implementation(project(":core:designsystem"))
    implementation(project(":core:data"))
    implementation(project(":core:scanner"))
    implementation(project(":core:rules"))
    implementation(libs.androidx.appcompat)
    implementation(libs.androidx.work.runtime.ktx)

    implementation(libs.androidx.core.ktx)
    implementation(libs.androidx.activity.compose)
    implementation(libs.androidx.lifecycle.runtime.ktx)
    implementation(libs.androidx.lifecycle.viewmodel.compose)
    implementation(platform(libs.androidx.compose.bom))
    implementation(libs.androidx.compose.ui)
    implementation(libs.androidx.compose.ui.tooling.preview)
    implementation(libs.androidx.compose.material3)
    debugImplementation(libs.androidx.compose.ui.tooling)

    testImplementation(libs.junit)
    // Day 23: accessibility checks and screenshots of the screens at 200% text, on the JVM
    // with Robolectric (src/test/.../A11yRules.kt). Test only: nothing here ships in the app.
    testImplementation(libs.robolectric)
    testImplementation(libs.roborazzi)
    testImplementation(libs.roborazzi.compose)
    testImplementation(platform(libs.androidx.compose.bom))
    testImplementation(libs.androidx.compose.ui.test.junit4)
}
