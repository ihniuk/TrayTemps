#define MyAppName "TrayTemps"
#define MyAppVersion "1.1.1"
#define MyAppPublisher "TrayTemps"
#define MyAppURL "https://github.com/ihniuk/TrayTemps"
#define MyAppExeName "TrayTemps.exe"

[Setup]
AppId={{8F9C6E2A-4D71-4B53-9A2E-6C1F5A8D3B10}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputDir=..\dist
OutputBaseFilename=TrayTemps-Setup
SetupIconFile=..\assets\TrayTemps.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
AppMutex=Global\TrayTemps_SingleInstance_Mutex
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "autostart"; Description: "Start {#MyAppName} automatically when Windows starts (elevated, no UAC prompt)"; GroupDescription: "Additional options:"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\TrayTemps.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\TrayTemps.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\lib\*.dll"; DestDir: "{app}\lib"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Remove any legacy non-elevated HKCU Run entry to avoid duplicate launches
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "TrayTemps"; Flags: deletevalue

[Run]
Filename: "schtasks.exe"; Parameters: "/Create /F /RL HIGHEST /SC ONLOGON /TN ""TrayTempsAutoStart"" /TR ""\""{app}\{#MyAppExeName}\"""""; Tasks: autostart; Flags: runhidden waituntilterminated
Filename: "https://github.com/namazso/PawnIO.Setup/releases/latest"; Description: "Open official PawnIO driver download page (needed for full CPU/RAM/fan sensors)"; Check: not IsPawnIoInstalled; Flags: shellexec postinstall skipifsilent
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "schtasks.exe"; Parameters: "/Delete /F /TN ""TrayTempsAutoStart"""; RunOnceId: "RemoveTrayTempsStartupTask"; Flags: runhidden waituntilterminated

[Code]
function IsPawnIoInstalled(): Boolean;
begin
  Result := RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\PawnIO') or
            FileExists(ExpandConstant('{sys}\drivers\PawnIO.sys'));
end;
