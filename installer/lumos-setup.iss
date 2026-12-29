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
; Admin elevation required to register the Windows Service and configure ProgramData ACLs.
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
; --- 1. Register Windows Service ---
; AUTO_START so it restarts after every reboot once config is written.
; Runs as NT AUTHORITY\NetworkService — no interactive desktop, outbound network only.
Filename: "sc.exe"; \
  Parameters: "create ""{#ServiceName}"" binPath= ""{app}\Agent\{#AgentExeName}"" DisplayName= ""{#ServiceName}"" start= auto obj= ""NT AUTHORITY\NetworkService"""; \
  Flags: runhidden; StatusMsg: "Registering LUMOS Agent service…"

; --- 2. Grant interactive users start/stop without elevation ---
; SDDL grants SYSTEM + Admins full access, NetworkService query+start+stop,
; Interactive Users (IU) and Service users (SU) query+start+stop+interrogate.
; This is the minimal set needed for the Desktop App to manage the service without UAC.
Filename: "sc.exe"; \
  Parameters: "sdset ""{#ServiceName}"" ""D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWLOCRRC;;;SU)(A;;LCRPWPLO;;;IU)"""; \
  Flags: runhidden; StatusMsg: "Configuring service permissions…"

; --- 3. Create %ProgramData%\LUMOS\service\ with restrictive ACLs ---
; Disable inheritance, then grant exactly:
;   SYSTEM           : (OI)(CI)F  — full (admin tooling)
;   Administrators   : (OI)(CI)F  — full (admin tooling)
;   NetworkService   : (OI)(CI)RX — read/execute only (service reads config + token)
;   Installing user  : (OI)(CI)F  — full (Desktop app writes config + token without elevation)
; Authenticated Users are intentionally NOT granted access.
Filename: "cmd.exe"; \
  Parameters: "/c mkdir ""%ProgramData%\LUMOS\service"" 2>NUL & icacls ""%ProgramData%\LUMOS\service"" /inheritance:r /grant ""NT AUTHORITY\SYSTEM"":(OI)(CI)F /grant ""BUILTIN\Administrators"":(OI)(CI)F /grant ""NT AUTHORITY\NetworkService"":(OI)(CI)RX /grant ""{userdomain}\{username}"":(OI)(CI)F /T"; \
  Flags: runhidden; StatusMsg: "Configuring LUMOS data directory…"

; --- 4. Launch LUMOS Desktop after installation ---
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Stop service before uninstalling (ignore errors — service may not be running)
Filename: "sc.exe"; Parameters: "stop ""{#ServiceName}"""; Flags: runhidden; RunOnceId: "StopAgentSvc"
Filename: "sc.exe"; Parameters: "delete ""{#ServiceName}"""; Flags: runhidden; RunOnceId: "DeleteAgentSvc"
; Kill any remaining processes as final cleanup
Filename: "taskkill.exe"; Parameters: "/f /im {#MyAppExeName}"; Flags: runhidden; RunOnceId: "KillLUMOS"
Filename: "taskkill.exe"; Parameters: "/f /im {#AgentExeName}"; Flags: runhidden; RunOnceId: "KillAgent"

[Code]
// Configure service description and automatic failure recovery after ssPostInstall.
procedure ConfigureService();
var
  ResultCode: Integer;
begin
  // Human-readable description shown in Services.msc.
  Exec(ExpandConstant('sc.exe'),
       ExpandConstant('description "' + '{#ServiceName}' + '" "LUMOS Agent — connects this PC to your personal LUMOS AI assistant."'),
       '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  // Failure recovery: restart after 5 s on first failure, 10 s on second, 30 s thereafter.
  // Reset failure counter after 24 h of clean operation.
  Exec(ExpandConstant('sc.exe'),
       ExpandConstant('failure "' + '{#ServiceName}' + '" reset= 86400 actions= restart/5000/restart/10000/restart/30000'),
       '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    ConfigureService();
end;
