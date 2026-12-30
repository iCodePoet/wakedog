import org.jetbrains.kotlin.gradle.dsl.JvmTarget
import org.jetbrains.kotlin.gradle.dsl.KotlinVersion

plugins {
    alias(libs.plugins.kotlin.jvm)
    // For the reference scores in the tests.
    alias(libs.plugins.kotlin.serialization)
    alias(libs.plugins.maven.publish)
}

java {
    sourceCompatibility = JavaVersion.VERSION_17
    targetCompatibility = JavaVersion.VERSION_17
}

kotlin {
    // So that apps with an older Kotlin version can use the library too.
    coreLibrariesVersion = "2.1.0"
    compilerOptions {
        jvmTarget = JvmTarget.JVM_17
        languageVersion = KotlinVersion.KOTLIN_2_1
        apiVersion = KotlinVersion.KOTLIN_2_1
        optIn.add("io.github.icodepoet.wakedog.InternalWakeDogApi")
    }
}

dependencies {
    // Both ONNX Runtime artifacts share the same Java API. The listener or the app brings the Android one,
    // and the tests here run on a computer with the desktop one.
    compileOnly(libs.onnxruntime.jvm)

    testImplementation(project(":spec"))
    testImplementation(libs.onnxruntime.jvm)
    testImplementation(libs.junit)
}

mavenPublishing {
    coordinates(artifactId = "wakedog-core")
    pom {
        name = "WakeDog Core"
        description = "Finds wake words in audio that your app already has, on the device and offline, with openWakeWord models."
    }
}

val specDir = rootDir.resolve("../spec").canonicalFile
val modelsDir = providers.environmentVariable("WAKEDOG_MODELS_DIR")
    .orElse(rootDir.resolve("../.models").canonicalPath)

// The two models that every word needs are part of the engine.
tasks.processResources {
    from(specDir.resolve("models")) {
        include("*.onnx")
        into("io/github/icodepoet/wakedog/engine")
    }
}

tasks.test {
    inputs.dir(specDir)
    inputs.files(fileTree(modelsDir.get()))
    systemProperty("wakedog.spec", specDir.path)
    systemProperty("wakedog.models", modelsDir.get())
    testLogging {
        events("passed", "skipped", "failed")
        exceptionFormat = org.gradle.api.tasks.testing.logging.TestExceptionFormat.FULL
    }
}
