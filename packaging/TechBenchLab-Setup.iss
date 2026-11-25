; TechBench Lab (prototype) Windows installer — separate from WorkshopOS release
; Build via: packaging/build-client.ps1 -Channel Prototype

#ifndef MyAppVersion
  #define MyAppVersion "1.2.44"
#endif
#ifndef PublishDir
  #define PublishDir "out\client-proto"
#endif
#ifndef DistDir
  #define DistDir "dist"
#endif

#define MyAppName "TechBench Lab"
#define MyAppPublisher "TechBench Lab"
#define MyAppExeName "TechBenchLab.exe"

[Setup]
; Distinct AppId so Lab installs beside WorkshopOS without replacing it.
AppId={{B9D4F3A2-0C5E-5F7B-9A32-8D1E6C02B4F3}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\TechBenchLab
DefaultGroupName=TechBench Lab
DisableProgramGroupPage=yes
OutputDir={#DistDir}
OutputBaseFilename=TechBenchLab-Setup-{#MyAppVersion}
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
Name: "startup"; Description: "Start TechBench Lab when Windows starts"; GroupDescription: "Startup:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon
Name: "{userstartup}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: startup

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch TechBench Lab"; Flags: nowait postinstall skipifsilent

[Code]
function InitializeSetup(): Boolean;
begin
  Result := True;
  MsgBox('This is the TechBench Lab PROTOTYPE client (not WorkshopOS). After install, pair at http://<server>:5088/connect.', mbInformation, MB_OK);
end;
