; LUMOS Desktop Installer — Inno Setup 6
; Build: iscc installer\lumos-setup.iss /DMyAppVersion=1.x.x /DDesktopBuildDir=artifacts\desktop\publish /DAgentBuildDir=artifacts\agent\publish

#define MyAppName "LUMOS"
#define MyAppPublisher "LUMOS Personal AI"
#define MyAppURL "https://lumos.local"
#define MyAppExeName "LUMOS.exe"
#define AgentExeName "Lumos.Agent.exe"
#define ServiceName "LUMOS Agent"
#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif
#ifndef DesktopBuildDir
  #define DesktopBuildDir "..\artifacts\desktop\publish"
#endif
#ifndef AgentBuildDir
  #define AgentBuildDir "..\artifacts\agent\publish"
#endif

[Setup]
AppId={{6E8A1F3D-9C2B-4E7A-B1F5-3D8E2C4A5B6F}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
DefaultDirName={autopf}\LUMOS
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
LicenseFile=
OutputDir=..\artifacts\installer
OutputBaseFilename=LUMOS-Setup-{#MyAppVersion}
SetupIconFile=lumos.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
WizardResizable=no
DisableWelcomePage=no
DisableDirPage=no
DisableReadyPage=no
ArchitecturesInstallIn64BitMode=x64os
ArchitecturesAllowed=x64os
; Admin elevation is required to register the Windows Service and configure ProgramData ACLs.
PrivilegesRequired=admin
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName} Personal AI
CloseApplications=yes
RestartIfNeededByRun=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "startuprun"; Description: "Start LUMOS when Windows starts"; GroupDescription: "Startup:"; Flags: unchecked

[Files]
; Desktop app (self-contained win-x64)
Source: "{#DesktopBuildDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Agent (self-contained win-x64) in Agent\ subdirectory
Source: "{#AgentBuildDir}\*"; DestDir: "{app}\Agent"; Flags: ignoreversion recursesubdirs createallsubdirs
; Tray icon for the app to find at runtime
Source: "installer\lumos.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Run at startup (optional, user-opt-in via task above)
Root: HKCU; Subkey: "SOFTWARE\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "LUMOS"; ValueData: """{app}\{#MyAppExeName}"""; Tasks: startuprun; Flags: uninsdeletevalue

[Run]
; Register Windows Service (DEMAND_START, runs as NetworkService — started by Desktop after enrollment)
; NetworkService has outbound network access and can read/write ProgramData (member of Authenticated Users).
Filename: "sc.exe"; Parameters: "create ""{#ServiceName}"" binPath= ""{app}\Agent\{#AgentExeName}"" DisplayName= ""{#ServiceName}"" start= demand obj= ""NT AUTHORITY\NetworkService"""; \
  Flags: runhidden; StatusMsg: "Registering LUMOS Agent service…"
; Create ProgramData\LUMOS\service directory. Grant Authenticated Users (includes NetworkService and
; the interactive user) full control so the Desktop can write config without elevation.
Filename: "cmd.exe"; Parameters: "/c mkdir ""%ProgramData%\LUMOS\service"" 2>NUL && icacls ""%ProgramData%\LUMOS\service"" /grant ""Authenticated Users"":(OI)(CI)F /T"; \
  Flags: runhidden; StatusMsg: "Configuring LUMOS data directory…"
; Launch LUMOS Desktop after installation
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Stop the service before uninstalling
Filename: "sc.exe"; Parameters: "stop ""{#ServiceName}"""; Flags: runhidden; RunOnceId: "StopAgentSvc"
; Delete the Windows Service
Filename: "sc.exe"; Parameters: "delete ""{#ServiceName}"""; Flags: runhidden; RunOnceId: "DeleteAgentSvc"
; Kill any running processes as a final cleanup
Filename: "taskkill.exe"; Parameters: "/f /im {#MyAppExeName}"; Flags: runhidden; RunOnceId: "KillLUMOS"
Filename: "taskkill.exe"; Parameters: "/f /im {#AgentExeName}"; Flags: runhidden; RunOnceId: "KillAgent"

[Code]
// SetServiceDescription: adds a human-readable description to the service after creation.
procedure SetServiceDescription();
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('sc.exe'),
       ExpandConstant('description "' + '{#ServiceName}' + '" "LUMOS Agent — connects this PC to your personal LUMOS AI server."'),
       '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    SetServiceDescription();
end;
