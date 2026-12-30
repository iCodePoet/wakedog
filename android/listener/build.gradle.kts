import com.vanniktech.maven.publish.AndroidSingleVariantLibrary
import com.vanniktech.maven.publish.JavadocJar
import com.vanniktech.maven.publish.SourcesJar
import org.jetbrains.kotlin.gradle.dsl.JvmTarget
import org.jetbrains.kotlin.gradle.dsl.KotlinVersion

plugins {
    alias(libs.plugins.android.library)
    alias(libs.plugins.maven.publish)
}

android {
    // The app has the shorter name, and two modules cannot have the same one.
    namespace = "io.github.icodepoet.wakedog.listener"
    compileSdk = 36
    defaultConfig {
        minSdk = 26
        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
        consumerProguardFiles("consumer-rules.pro")
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    sourceSets {
        getByName("androidTest").assets.directories += listOf(
            rootDir.resolve("../spec/testdata").path,
            // From scripts/fetch-models.sh. They only go into the test app, which nobody publishes.
            System.getenv("WAKEDOG_MODELS_DIR") ?: rootDir.resolve("../.models").path,
        )
    }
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
    api(project(":engine"))
    implementation(libs.androidx.annotation)
    implementation(libs.onnxruntime.android.library)

    androidTestImplementation(libs.androidx.test.core)
    androidTestImplementation(libs.androidx.test.ext.junit)
    androidTestImplementation(libs.androidx.test.rules)
    androidTestImplementation(libs.androidx.test.runner)
}

mavenPublishing {
    configure(AndroidSingleVariantLibrary(JavadocJar.Empty(), SourcesJar.Sources(), "release"))
    coordinates(artifactId = "wakedog")
    pom {
        name = "WakeDog"
        description = "Listens to the microphone and runs your code when somebody says your wake word. " +
            "On the device and offline, with openWakeWord models."
    }
}

// The license asks for both files in every copy.
tasks.withType<Zip>().matching { it.name == "bundleReleaseAar" }.configureEach {
    from(rootDir.resolve("..")) { include("LICENSE", "NOTICE") }
}
