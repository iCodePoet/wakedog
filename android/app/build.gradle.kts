plugins {
    alias(libs.plugins.android.application)
    alias(libs.plugins.compose.compiler)
}

val appVersion = "0.2.0"

android {
    namespace = "io.github.icodepoet.wakedog"
    compileSdk = 36

    defaultConfig {
        applicationId = "io.github.icodepoet.wakedog"
        minSdk = 26
        targetSdk = 36
        versionCode = 3
        versionName = appVersion
        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
        ndk {
            // ONNX Runtime is large, so only include the CPU types that are needed.
            // The emulator tests pass -Pwakedog.abis=x86_64.
            val abis = providers.gradleProperty("wakedog.abis").getOrElse("arm64-v8a,armeabi-v7a")
            abiFilters += abis.split(",")
        }
    }

    signingConfigs {
        // A public test key, so that each preview APK installs over the previous one.
        // Releases have another key, which is not in this repository. See android/README.md.
        create("preview") {
            storeFile = file("preview.keystore")
            storePassword = "wakedog"
            keyAlias = "preview"
            keyPassword = "wakedog"
        }
    }

    buildTypes {
        create("preview") {
            initWith(getByName("release"))
            applicationIdSuffix = ".preview"
            versionNameSuffix = "-preview"
            signingConfig = signingConfigs.getByName("preview")
            matchingFallbacks += "release"
        }
    }
    // Test the same code that people install. A release only has another app ID and key.
    testBuildType = "preview"

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    buildFeatures {
        compose = true
    }
    sourceSets {
        getByName("androidTest").assets.directories.add(rootDir.resolve("../spec/testdata").path)
    }
}

kotlin {
    compilerOptions {
        optIn.add("io.github.icodepoet.wakedog.InternalWakeDogApi")
    }
}

abstract class CopyAssets : DefaultTask() {
    @get:InputFiles
    @get:PathSensitive(PathSensitivity.NAME_ONLY)
    abstract val files: ConfigurableFileCollection

    @get:OutputDirectory
    abstract val outputDir: DirectoryProperty

    @TaskAction
    fun copy() = files.forEach { it.copyTo(outputDir.get().file(it.name).asFile, overwrite = true) }
}

// The app ships the shared catalog as is, so there is one copy for every platform.
val copySpecAssets = tasks.register<CopyAssets>("copySpecAssets") {
    files.from(rootDir.resolve("../spec/catalog.json"), rootDir.resolve("../NOTICE"))
}
androidComponents.onVariants { variant ->
    variant.sources.assets?.addGeneratedSourceDirectory(copySpecAssets, CopyAssets::outputDir)
}

tasks.register("printVersion") {
    val version = appVersion
    doLast { println(version) }
}

dependencies {
    implementation(project(":listener"))
    implementation(project(":spec"))
    implementation(libs.onnxruntime.android)
    implementation(libs.androidx.activity.compose)
    implementation(platform(libs.androidx.compose.bom))
    implementation(libs.androidx.compose.foundation)
    implementation(libs.androidx.compose.material3)
    implementation(libs.androidx.core.ktx)
    implementation(libs.androidx.lifecycle.runtime.compose)
    implementation(libs.androidx.lifecycle.viewmodel.compose)
    implementation(libs.kotlinx.coroutines.android)

    androidTestImplementation(libs.androidx.test.core)
    androidTestImplementation(libs.androidx.test.ext.junit)
    androidTestImplementation(libs.androidx.test.rules)
    androidTestImplementation(libs.androidx.test.runner)
}
