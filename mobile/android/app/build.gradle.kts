import java.util.Properties

plugins {
    id("com.android.application")
    // The Flutter Gradle Plugin must be applied after the Android and Kotlin Gradle plugins.
    id("dev.flutter.flutter-gradle-plugin")
}

// The Play upload key (android/key.properties, git-ignored). Used only when
// WORDOS_UPLOAD_SIGNING=1, i.e. for the bundle sent to Google Play. Student
// APKs stay on the debug key: switching their key would make every installed
// copy refuse the update until uninstalled (CLAUDE.md).
val uploadKey = Properties().apply {
    val file = rootProject.file("key.properties")
    if (file.exists()) file.inputStream().use { load(it) }
}
val useUploadKey = System.getenv("WORDOS_UPLOAD_SIGNING") == "1" && !uploadKey.isEmpty

android {
    namespace = "com.wordos.wordos"
    compileSdk = 37
    ndkVersion = flutter.ndkVersion

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
        // Required by flutter_local_notifications (ADR-076): scheduling a
        // notification uses java.time, which older Android versions do not
        // have. Without this the app fails to build at all, with an error that
        // names the library rather than this line.
        isCoreLibraryDesugaringEnabled = true
    }

    defaultConfig {
        // TODO: Specify your own unique Application ID (https://developer.android.com/studio/build/application-id.html).
        applicationId = "com.wordos.wordos"
        // You can update the following values to match your application needs.
        // For more information, see: https://flutter.dev/to/review-gradle-config.
        minSdk = flutter.minSdkVersion
        targetSdk = flutter.targetSdkVersion
        versionCode = flutter.versionCode
        versionName = flutter.versionName
    }

    signingConfigs {
        if (useUploadKey) {
            create("upload") {
                storeFile = file(uploadKey.getProperty("storeFile"))
                storePassword = uploadKey.getProperty("storePassword")
                keyAlias = uploadKey.getProperty("keyAlias")
                keyPassword = uploadKey.getProperty("keyPassword")
            }
        }
    }

    buildTypes {
        release {
            // Debug key for student APKs; the upload key for the Play bundle.
            signingConfig = signingConfigs.getByName(if (useUploadKey) "upload" else "debug")
        }
    }
}

kotlin {
    compilerOptions {
        jvmTarget = org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17
    }
}

flutter {
    source = "../.."
}

dependencies {
    // The other half of `isCoreLibraryDesugaringEnabled`, above.
    coreLibraryDesugaring("com.android.tools:desugar_jdk_libs:2.1.4")
}
