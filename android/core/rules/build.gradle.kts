// Risk engine: evaluates data/rules/android.json against scan results and
// turns findings into the 0-100 score. Pure Kotlin, tested on the JVM.
plugins {
    alias(libs.plugins.kotlin.jvm)
    alias(libs.plugins.kotlin.serialization)
}

kotlin {
    compilerOptions {
        jvmTarget.set(org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17)
    }
}

java {
    sourceCompatibility = JavaVersion.VERSION_17
    targetCompatibility = JavaVersion.VERSION_17
}

dependencies {
    api(project(":core:model"))
    implementation(libs.kotlinx.serialization.json)
    testImplementation(libs.junit)
}

// Tests read the real rule file from the repository's data folder.
tasks.withType<Test>().configureEach {
    systemProperty("rules.android", rootProject.file("../data/rules/android.json").absolutePath)
}
