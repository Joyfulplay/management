plugins {
    id("com.android.application") version "8.7.3"
    id("org.jetbrains.kotlin.android") version "2.0.21"
}
android {
    namespace = "local.timeflow"
    compileSdk = 35
    defaultConfig {
        applicationId = "local.timeflow"
        minSdk = 26
        targetSdk = 35
        versionCode = 10501
        versionName = "1.5.1"
    }
}

