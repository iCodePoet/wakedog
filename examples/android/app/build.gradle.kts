plugins {
    id("com.android.application")
}

android {
    namespace = "com.example.wakeword"
    compileSdk = 36
    defaultConfig {
        applicationId = "com.example.wakeword"
        minSdk = 26
        targetSdk = 36
        versionCode = 1
        versionName = "1.0"
    }
    buildTypes {
        release {
            isMinifyEnabled = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"))
            // So that you can try the small build too. Use your own key for a real app.
            signingConfig = signingConfigs.getByName("debug")
        }
    }
}

dependencies {
    implementation("io.github.icodepoet:wakedog:0.2.0")
}
