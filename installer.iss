#ifndef AppVersion
  #error AppVersion must be passed by build.ps1
#endif
#ifndef SourceDir
  #error SourceDir must be passed by build.ps1
#endif

#define AppName "Network & System Monitor"
#define AppExeName "NetworkMonitor.exe"

[Setup]
AppId={{5AA03A60-1278-4B18-9A25-4B7A443A6E48}}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Network & System Monitor
AppPublisherURL=https://github.com/Lexod24/network-monitor-diagnostic
AppSupportURL=https://github.com/Lexod24/network-monitor-diagnostic/issues
AppUpdatesURL=https://github.com/Lexod24/network-monitor-diagnostic/releases/latest
DefaultDirName={localappdata}\Programs\Network & System Monitor
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
SetupIconFile={#SourceDir}\assets\NetworkMonitor.ico
UninstallDisplayIcon={app}\{#AppExeName}
OutputDir={#SourceDir}\dist
OutputBaseFilename=NetworkSystemMonitor-Setup-{#AppVersion}
ArchitecturesAllowed=x86 x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
VersionInfoVersion={#AppVersion}.0
VersionInfoProductVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoCompany=Network & System Monitor
Uninstallable=yes
CreateUninstallRegKey=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: checkedonce

[Files]
Source: "{#SourceDir}\dist\NetworkMonitor.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\README.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon
