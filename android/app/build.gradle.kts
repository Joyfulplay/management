plugins {
    id("com.android.application") version "9.1.1"

}
android {
    namespace = "local.timeflow"
    compileSdk = 37
    defaultConfig {
        applicationId = "local.timeflow"
        minSdk = 26
        targetSdk = 37
        versionCode = 10502
        versionName = "1.5.2"
    }
}
