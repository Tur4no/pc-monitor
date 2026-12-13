plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

android {
    namespace = "io.github.tur4no.pcmonitor"
    // Por defecto 35. Para la versión de Android 16: gradlew assembleRelease -PtargetApi=36
    val targetApi = (project.findProperty("targetApi") as String?)?.toInt() ?: 35
    compileSdk = targetApi

    defaultConfig {
        applicationId = "io.github.tur4no.pcmonitor"
        // Android 5.0: celulares viejos (ver Docs\PRD.md).
        minSdk = 21
        targetSdk = targetApi
        versionCode = 1
        versionName = "0.1.0"
    }

    signingConfigs {
        create("release") {
            // Clave propia, en ~/.gradle/gradle.properties (fuera del repo). Sin esos datos se usa la de prueba.
            val store = project.findProperty("PCMONITOR_STORE_FILE") as String?
            if (store != null) {
                storeFile = file(store)
                storePassword = project.findProperty("PCMONITOR_STORE_PASSWORD") as String?
                keyAlias = project.findProperty("PCMONITOR_KEY_ALIAS") as String?
                keyPassword = project.findProperty("PCMONITOR_KEY_PASSWORD") as String?
            }
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"))
            signingConfig = if (project.hasProperty("PCMONITOR_STORE_FILE")) signingConfigs.getByName("release")
                            else signingConfigs.getByName("debug")
        }
    }
    packaging { resources.excludes += listOf("kotlin/**", "META-INF/*.version") }
    lint { checkReleaseBuilds = false }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    kotlinOptions {
        jvmTarget = "17"
    }
}

dependencies {
    // Escaneo del QR con la cámara; no depende de Google Play Services (sirve en celulares viejos).
    implementation("com.journeyapps:zxing-android-embedded:4.3.0")
    // zxing-android-embedded la usa (ContextCompat) pero no la trae: sin esto la cámara se cierra al abrir.
    implementation("androidx.core:core:1.13.1")
}
