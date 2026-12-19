[Setup]
AppId=TimeFlow.Desktop.1.5
AppName=TimeFlow 1.5
AppVersion=1.5.1
AppMutex=Local\TimeFlow.Windows.01a26b48.1.5
DefaultDirName={localappdata}\Programs\TimeFlow 1.5
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
DisableWelcomePage=yes
ShowLanguageDialog=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=no
DisableFinishedPage=yes
SetupIconFile=..\TimeFlow\Assets\AppIcon.ico
UninstallDisplayIcon={app}\TimeFlow.exe
OutputDir=..\..\out
OutputBaseFilename=TimeFlow-1.5-Setup-x64
Compression=lzma2/fast
SolidCompression=yes

[Languages]
Name: "zh"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "..\..\out\InstallFiles\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"

[Icons]
Name: "{userdesktop}\TimeFlow 1.5"; Filename: "{app}\TimeFlow.exe"; WorkingDir: "{app}"; IconFilename: "{app}\TimeFlow.exe"; AppUserModelID: "TimeFlow.Desktop.1.5"
Name: "{userprograms}\TimeFlow 1.5"; Filename: "{app}\TimeFlow.exe"; WorkingDir: "{app}"; IconFilename: "{app}\TimeFlow.exe"; AppUserModelID: "TimeFlow.Desktop.1.5"

[Run]
Filename: "{app}\TimeFlow.exe"; WorkingDir: "{app}"; Flags: nowait skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Value: String;
begin
  if CurUninstallStep = usUninstall then
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'TimeFlow 1.5', Value) then
      if CompareText(Value, ExpandConstant('"{app}\TimeFlow.exe" --tray')) = 0 then
        RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'TimeFlow 1.5');
end;

