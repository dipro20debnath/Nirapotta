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
    implementation(libs.zxing.core)
    testImplementation(libs.junit)
}

// Tests read the real rule file from the repository's data folder. Declared as an input:
// otherwise a change to the rules alone was served from the build cache, untested.
tasks.withType<Test>().configureEach {
    val rules = rootProject.file("../data/rules/android.json")
    systemProperty("rules.android", rules.absolutePath)
    inputs.file(rules).withPathSensitivity(PathSensitivity.NONE).withPropertyName("androidRules")
    // Link checker: the same rules and test links as Windows.
    val linkRules = rootProject.file("../data/links/link-rules.json")
    val linkCases = rootProject.file("../data/links/link-cases.json")
    systemProperty("links.rules", linkRules.absolutePath)
    systemProperty("links.cases", linkCases.absolutePath)
    inputs.files(linkRules, linkCases).withPathSensitivity(PathSensitivity.NONE).withPropertyName("linkData")
    // Message checker: scam signals and the messages they are tested with.
    val messageRules = rootProject.file("../data/messages/scam-signals.json")
    val messageCases = rootProject.file("../data/messages/message-cases.json")
    systemProperty("messages.rules", messageRules.absolutePath)
    systemProperty("messages.cases", messageCases.absolutePath)
    inputs.files(messageRules, messageCases).withPathSensitivity(PathSensitivity.NONE).withPropertyName("messageData")
    val lessons = rootProject.file("../data/lessons/lessons.json")
    systemProperty("lessons", lessons.absolutePath)
    inputs.file(lessons).withPathSensitivity(PathSensitivity.NONE).withPropertyName("lessons")
}
