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
    val vectors = rootProject.file("../data/schemas/event-chain-vectors.json")
    systemProperty("event.vectors", vectors.absolutePath)
    // Declared, or a change to the vectors alone would not re-run the tests.
    inputs.file(vectors).withPathSensitivity(PathSensitivity.NONE).withPropertyName("eventVectors")
    // CI checks this file with tools/event_chain.py verify (Kotlin export, Python checker).
    // Declared as an output so that a test run restored from the build cache (CI, nothing
    // changed in this module) brings the file back too; without it CI found no file.
    val export = layout.buildDirectory.file("event-export-sample.json")
    systemProperty("event.export.out", export.get().asFile.absolutePath)
    outputs.file(export).withPropertyName("eventExportSample")
}
