import com.vanniktech.maven.publish.MavenPublishBaseExtension

plugins {
    alias(libs.plugins.android.application) apply false
    alias(libs.plugins.android.library) apply false
    alias(libs.plugins.kotlin.jvm) apply false
    alias(libs.plugins.kotlin.serialization) apply false
    alias(libs.plugins.compose.compiler) apply false
    alias(libs.plugins.maven.publish) apply false
}

val libraryVersion = rootDir.resolve("../VERSION").readText().trim()

// What the two libraries for other apps have in common. Each one adds its name and description.
subprojects {
    plugins.withId("com.vanniktech.maven.publish") {
        group = "io.github.icodepoet"
        version = libraryVersion
        configure<MavenPublishBaseExtension> {
            // A version on Maven Central is final, so somebody looks at it there and presses Publish. See docs/releasing.md.
            publishToMavenCentral(automaticRelease = false)
            // Maven Central needs signatures. Trying the library out with publishToMavenLocal does not.
            if (providers.gradleProperty("signingInMemoryKey").isPresent) signAllPublications()
            pom {
                url = "https://github.com/iCodePoet/wakedog"
                inceptionYear = "2026"
                licenses {
                    license {
                        name = "Apache-2.0"
                        url = "https://www.apache.org/licenses/LICENSE-2.0"
                    }
                }
                developers {
                    developer {
                        id = "iCodePoet"
                        name = "The WakeDog contributors"
                        url = "https://github.com/iCodePoet/wakedog"
                    }
                }
                scm {
                    url = "https://github.com/iCodePoet/wakedog"
                    connection = "scm:git:https://github.com/iCodePoet/wakedog.git"
                    developerConnection = "scm:git:https://github.com/iCodePoet/wakedog.git"
                }
            }
        }
        // The license asks for both files in every copy.
        tasks.withType<Jar>().configureEach {
            from(rootDir.resolve("..")) {
                include("LICENSE", "NOTICE")
                into("META-INF/wakedog")
            }
        }
    }
}
