param([ValidateSet('1.3','1.4','1.5')]$Version)
$ErrorActionPreference='Stop'
Push-Location "$PSScriptRoot/$Version"
try {
dotnet run --project windows/Checks -c Release -p:NuGetAudit=false -p:UseSharedCompilation=false
if($LASTEXITCODE){throw "Checks failed"}
dotnet publish windows/TimeFlow -c Release -p:Platform=x64 -r win-x64 --self-contained true -p:WindowsAppSDKSelfContained=true -p:NuGetAudit=false -p:UseSharedCompilation=false -o out/InstallFiles
if($LASTEXITCODE){throw "Publish failed"}
& "$PSScriptRoot/../out/Inno/ISCC.exe" /Q windows/Installer/TimeFlow.iss
if($LASTEXITCODE){throw "Installer failed"}

} finally { Pop-Location }
