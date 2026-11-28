; Workshop OS native WinUI installer (Inno Setup 6)
#ifndef MyAppVersion
  #define MyAppVersion "2.0.11"
#endif
#ifndef PublishDir
  #define PublishDir "out\client"
#endif
#ifndef DistDir
  #define DistDir "dist"
#endif

#define MyAppName "Workshop OS"
#define MyAppPublisher "Workshop OS"
#define MyAppExeName "WorkshopOS.Client.exe"

[Setup]
AppId={{B7D4E2F1-9B4D-4E6A-8F21-7C0D5B91A3E3}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\WorkshopOS
DefaultGroupName=Workshop OS
DisableProgramGroupPage=yes
OutputDir={#DistDir}
OutputBaseFilename=WorkshopOS-Setup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
UninstallDisplayIcon={app}\{#MyAppExeName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional icons:"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch Workshop OS"; Flags: nowait postinstall skipifsilent

[Code]
function InitializeSetup(): Boolean;
begin
  Result := True;
  MsgBox('After install: start the workshop API (scripts\start-server-windows.ps1 on the host PC), open Workshop OS, tap Use this PC, then finish the owner setup wizard. There is no default password.', mbInformation, MB_OK);
end;
