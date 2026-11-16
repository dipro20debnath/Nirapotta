// Pure Kotlin: domain types shared by every module. No Android APIs here, so
// the risk rules can be unit-tested on the JVM in milliseconds.
plugins {
    alias(libs.plugins.kotlin.jvm)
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
    testImplementation(libs.junit)
    testImplementation(libs.kotlinx.serialization.json)
}

tasks.withType<Test>().configureEach {
    // Shared with Windows and tools/event_chain.py: all three must compute the same hashes.
    systemProperty("event.vectors", rootProject.file("../data/schemas/event-chain-vectors.json").absolutePath)
    // CI checks this file with tools/event_chain.py verify (Kotlin export, Python checker).
    systemProperty("event.export.out", layout.buildDirectory.file("event-export-sample.json").get().asFile.absolutePath)
}
