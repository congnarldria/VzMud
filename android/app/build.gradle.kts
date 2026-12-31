import java.util.Properties

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

// Release signing material lives OUTSIDE the repository.
// Default: /workspace/vzmud-android-keystore/keystore.properties
// Override with the VZMUD_KEYSTORE_PROPS environment variable or -PvzmudKeystoreProps=<path>.
val keystorePropsPath: String = (project.findProperty("vzmudKeystoreProps") as String?)
    ?: System.getenv("VZMUD_KEYSTORE_PROPS")
    ?: "/workspace/vzmud-android-keystore/keystore.properties"
val keystorePropsFile = file(keystorePropsPath)
val keystoreProps = Properties().apply {
    if (keystorePropsFile.exists()) keystorePropsFile.inputStream().use { load(it) }
}
val hasReleaseKey = keystoreProps.getProperty("storeFile")?.let { file(it).exists() } == true

android {
    namespace = "com.congnarldria.vzmud"
    compileSdk = 36

    defaultConfig {
        applicationId = "com.congnarldria.vzmud"
        minSdk = 26
        targetSdk = 36
        versionCode = 1
        versionName = "0.1.0"
    }

    signingConfigs {
        if (hasReleaseKey) {
            create("release") {
                storeFile = file(keystoreProps.getProperty("storeFile"))
                storePassword = keystoreProps.getProperty("storePassword")
                keyAlias = keystoreProps.getProperty("keyAlias")
                keyPassword = keystoreProps.getProperty("keyPassword")
            }
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = false
            isShrinkResources = false
            if (hasReleaseKey) {
                signingConfig = signingConfigs.getByName("release")
            }
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions {
        jvmTarget = "17"
    }
}

dependencies {
    implementation("androidx.core:core-ktx:1.16.0")
    implementation("androidx.appcompat:appcompat:1.7.1")
}
