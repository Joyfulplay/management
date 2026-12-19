$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$tools=(Resolve-Path ../out/tooling).Path
$jdk=(Get-ChildItem $tools -Directory -Filter 'jdk-17*')[0].FullName
$java="$jdk/bin/java.exe"
$bt="$tools/android-15"
$lib="$tools/android-35-ext15/android.jar"
$stdlib="$tools/kotlin/kotlin-stdlib-2.0.21.jar"
function Confirm-BuildStep {if($LASTEXITCODE){throw "Build failed: $LASTEXITCODE"}}
New-Item -ItemType Directory -Force out/dex | Out-Null
& $java -cp "$tools/kotlin/*" org.jetbrains.kotlin.cli.jvm.K2JVMCompiler -no-stdlib -no-reflect -classpath "$lib;$stdlib" -jvm-target 1.8 app/src/main/java -d out/app.jar
Confirm-BuildStep
& $java -cp "$bt/lib/d8.jar" com.android.tools.r8.D8 --min-api 26 --lib $lib --output out/dex out/app.jar $stdlib
Confirm-BuildStep
(Get-Content app/src/main/AndroidManifest.xml -Raw).Replace('<manifest ', '<manifest package="local.timeflow" ') | Set-Content out/manifest.xml -Encoding utf8
& "$bt/aapt2.exe" compile --dir app/src/main/res -o out/resources.zip
Confirm-BuildStep
& "$bt/aapt2.exe" link -I ../out/tooling/android-35-ext15/android.jar --manifest out/manifest.xml -o out/base.apk out/resources.zip
Confirm-BuildStep
& "$jdk/bin/jar.exe" uf out/base.apk -C out/dex classes.dex
Confirm-BuildStep
& "$bt/zipalign.exe" -f 4 out/base.apk out/aligned.apk
Confirm-BuildStep
if(!(Test-Path out/debug.jks)){
    & "$jdk/bin/keytool.exe" -genkeypair -keystore out/debug.jks -storepass android -keypass android -alias androiddebugkey -dname 'CN=Android Debug,O=Android,C=US' -keyalg RSA -keysize 2048 -validity 10000
    Confirm-BuildStep
}
& $java -jar "$bt/lib/apksigner.jar" sign --ks out/debug.jks --ks-pass pass:android --out out/TimeFlow-1.5-debug.apk out/aligned.apk
Confirm-BuildStep
& $java -jar "$bt/lib/apksigner.jar" verify --verbose out/TimeFlow-1.5-debug.apk
Confirm-BuildStep
& "$bt/aapt.exe" dump badging out/TimeFlow-1.5-debug.apk
Confirm-BuildStep

