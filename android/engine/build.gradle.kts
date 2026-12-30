plugins {
    alias(libs.plugins.kotlin.jvm)
    alias(libs.plugins.kotlin.serialization)
}

java {
    sourceCompatibility = JavaVersion.VERSION_17
    targetCompatibility = JavaVersion.VERSION_17
}

kotlin {
    compilerOptions {
        jvmTarget.set(org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17)
    }
}

dependencies {
    // Both ONNX Runtime artifacts share the same Java API. The app brings the Android one,
    // and the tests here run on a computer with the desktop one.
    compileOnly(libs.onnxruntime.jvm)
    api(libs.kotlinx.serialization.json)

    testImplementation(libs.onnxruntime.jvm)
    testImplementation(libs.junit)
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
