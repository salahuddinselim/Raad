; Raad installer. Build with:  ISCC.exe installer\Raad.iss  (after dotnet publish to .\publish)
#define AppName "Raad"
#define AppVersion "3.0.0"
#define AppExe "Raad.exe"

[Setup]
; Same AppId as Boost (Raad's name before 3.0): installing Raad upgrades Boost in place, and Boost's uninstaller,
; which would delete the data folder, never runs. Raad moves that data across itself on first start.
AppId={{6F1B3C2A-8E47-4D2B-9A51-B0057C0FFEE1}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=SabrWare
VersionInfoVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\{#AppName}
; Boost lived in ...\Programs\Boost: install to the new folder, not the one the previous install used.
UsePreviousAppDir=no
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Per-user install: no admin prompt, uninstall from Settings > Apps.
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
SetupIconFile=..\src\Raad\Assets\raad.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputDir=..\dist
OutputBaseFilename=RaadSetup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: "startup"; Description: "Start Raad when I sign in (recommended, it works in the background)"
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Raad"; ValueData: """{app}\{#AppExe}"" --background"; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExe}"; Description: "Open Raad now"; Flags: postinstall nowait skipifsilent

[InstallDelete]
; What Boost (Raad's old name) left behind. Its data folder is NOT touched here: Raad moves it on first start.
Type: filesandordirs; Name: "{localappdata}\Programs\Boost"
Type: files; Name: "{autoprograms}\Boost.lnk"
Type: files; Name: "{autodesktop}\Boost.lnk"

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM {#AppExe} /F"; Flags: runhidden; RunOnceId: "StopRaad"

[UninstallDelete]
; Settings, activity log and history.
Type: filesandordirs; Name: "{localappdata}\Raad"
Type: filesandordirs; Name: "{app}"

[Code]
procedure StopRaad();
var Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM {#AppExe} /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
  // Boost.exe is Raad before the rename: close it too, so its folder can be removed.
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM Boost.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(500);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRaad();
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  // Raad re-adds its own Run value while running; make sure it is gone after uninstall.
  if CurUninstallStep = usPostUninstall then
  begin
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Raad');
  end;
end;
