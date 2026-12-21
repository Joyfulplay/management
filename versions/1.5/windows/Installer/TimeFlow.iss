[Setup]
AppId={code:UpgradeId}
AppName=TimeFlow
UsePreviousAppDir=yes
UsePreviousLanguage=no
AppVersion=1.5.2
AppMutex=Local\TimeFlow.Windows.01a26b48.1.5,Local\TimeFlow.Windows.01a26b48.1.4,Local\TimeFlow.Windows.01a26b48.1.3,Local\TimeFlow.Windows.01a26b48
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

[InstallDelete]
Type: files; Name: "{userdesktop}\{code:OldName}.lnk"; Check: RenameLinks
Type: files; Name: "{userprograms}\{code:OldName}.lnk"; Check: RenameLinks

[Icons]
Name: "{userdesktop}\{code:LinkName}"; Filename: "{app}\TimeFlow.exe"; WorkingDir: "{app}"; AppUserModelID: "TimeFlow.Desktop.1.5"
Name: "{userprograms}\{code:LinkName}"; Filename: "{app}\TimeFlow.exe"; WorkingDir: "{app}"; AppUserModelID: "TimeFlow.Desktop.1.5"

[Run]
Filename: "{app}\TimeFlow.exe"; WorkingDir: "{app}"; Flags: nowait skipifsilent

[Code]
const
  BaseId = 'TimeFlow.Desktop';
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
var
  SelectedId: String;

function Installed(Id: String): Boolean;
begin
  Result := RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + Id + '_is1');
end;

{ Keep the selected uninstall key stable for the entire setup, including upgrades. }
function UpgradeId(Param: String): String;
begin
  if SelectedId = '' then begin
    SelectedId := BaseId + '.1.5';
    if not Installed(SelectedId) then begin
      if Installed(BaseId + '.1.4') then SelectedId := BaseId + '.1.4'
      else if Installed(BaseId + '.1.3') then SelectedId := BaseId + '.1.3'
      else if Installed(BaseId) then SelectedId := BaseId;
    end;
  end;
  Result := SelectedId;
end;

function OldName(Param: String): String;
begin
  Result := 'TimeFlow';
  if UpgradeId('') <> BaseId then
    Result := Result + ' ' + Copy(SelectedId, Length(BaseId) + 2, 3);
end;

function LinkName(Param: String): String;
begin
  Result := 'TimeFlow';
  if (UpgradeId('') <> BaseId) and Installed(BaseId) then Result := OldName('');
end;

function RenameLinks: Boolean;
begin
  Result := Installed(UpgradeId('')) and (OldName('') <> LinkName(''));
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Value: String;
begin
  if CurStep <> ssPostInstall then Exit;
  if OldName('') = 'TimeFlow 1.5' then Exit;
  if RegQueryStringValue(HKCU, RunKey, OldName(''), Value) then
    if CompareText(Value, ExpandConstant('"{app}\TimeFlow.exe" --tray')) = 0 then
      if RegWriteStringValue(HKCU, RunKey, 'TimeFlow 1.5', Value) then
        RegDeleteValue(HKCU, RunKey, OldName(''));
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Value: String;
begin
  if CurUninstallStep = usUninstall then
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'TimeFlow 1.5', Value) then
      if CompareText(Value, ExpandConstant('"{app}\TimeFlow.exe" --tray')) = 0 then
        RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'TimeFlow 1.5');
end;
