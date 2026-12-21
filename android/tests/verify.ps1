$ErrorActionPreference='Stop'
Push-Location "$PSScriptRoot/../.."
try {
New-Item -ItemType Directory -Force out/bridge | Out-Null
Copy-Item android/tests/LanFixture.cs out/bridge/LanFixture.cs
Copy-Item android/tests/Bridge.cs out/bridge/Program.cs
Copy-Item android/tests/bridge.csproj out/bridge/bridge.csproj
dotnet run --project out/bridge -p:NuGetAudit=false -p:UseSharedCompilation=false
if($LASTEXITCODE){throw "Windows fixture failed"}
$java=(Get-ChildItem out/tooling/jdk*/bin/java.exe).FullName
$cp="out/tooling/json.jar;out/tooling/kotlin/kotlin-stdlib-2.0.21.jar"
& $java -cp 'out/tooling/kotlin/*' org.jetbrains.kotlin.cli.jvm.K2JVMCompiler -no-stdlib -no-reflect -classpath $cp android/app/src/main/java/local/timeflow/Model.kt android/app/src/main/java/local/timeflow/Lan.kt android/tests/LanTest.kt android/tests/DailyTest.kt android/app/src/main/java/local/timeflow/Daily.kt android/tests/Interop.kt -d out/bridge/tests.jar
if($LASTEXITCODE){throw "Kotlin compile failed"}
& $java -cp "$cp;out/bridge/tests.jar" local.timeflow.InteropKt
if($LASTEXITCODE){throw "Kotlin failed"}
dotnet out/bridge/bin/Debug/net10.0/bridge.dll verify
if($LASTEXITCODE){throw "Windows import failed"}
dotnet out/bridge/bin/Debug/net10.0/bridge.dll $java "$cp;out/bridge/tests.jar"
if($LASTEXITCODE){throw "LAN failed"}
} finally { Pop-Location }
