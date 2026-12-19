param([string]$From,[string]$To)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if(Test-Path $To){throw 'Version exists'}
New-Item -ItemType Directory $To | Out-Null
Copy-Item "$From/TimeFlow.slnx","$From/.gitignore" $To
foreach($f in Get-ChildItem "$From/windows" -Recurse -File){
    if($f.FullName -match '\\(bin|obj)\\'){continue}
    $dest=Join-Path "$PSScriptRoot/$To" ([IO.Path]::GetRelativePath("$PSScriptRoot/$From",$f.FullName))
    New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
    if($f.Name -in 'TimeFlow.csproj','TimeFlow.iss','App.xaml.cs','DesktopSettings.cs','MainWindow.xaml','MainWindow.xaml.cs'){
        Set-Content $dest ((Get-Content $f.FullName -Raw).Replace($From,$To)) -NoNewline
    }else{Copy-Item $f.FullName $dest}
}

