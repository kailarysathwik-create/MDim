; MDim (Musical Dimension) — Inno Setup 6 Installer Script
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId={{8F3B4A7E-6C2D-4D91-9A5E-4B1C8D2E7F01}
AppName=MDim — Musical Dimension
AppVersion={#AppVersion}
AppVerName=MDim {#AppVersion}
AppPublisher=MDim
AppPublisherURL=https://github.com/kailarysathwik-create/MDim
AppSupportURL=https://github.com/kailarysathwik-create/MDim/issues
AppUpdatesURL=https://github.com/kailarysathwik-create/MDim/releases
DefaultDirName={autopf}\MDim
DefaultGroupName=MDim
AllowNoIcons=yes
LicenseFile=..\LICENSE
OutputDir=..\dist
OutputBaseFilename=MDim-Setup-{#AppVersion}-win-x64
SetupIconFile=..\src\MDim.App\Assets\MDim.ico
UninstallDisplayIcon={app}\MDim.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
CloseApplications=yes
CloseApplicationsFilter=MDim.exe
RestartApplications=no
MinVersion=10.0.19041

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked
Name: "startup"; Description: "Start MDim automatically with &Windows (minimized to tray)"; GroupDescription: "Startup options:"

[Files]
Source: "..\publish\win-x64\MDim.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\MDim"; Filename: "{app}\MDim.exe"
Name: "{group}\Uninstall MDim"; Filename: "{uninstallexe}"
Name: "{autodesktop}\MDim"; Filename: "{app}\MDim.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "MDim"; ValueData: """{app}\MDim.exe"" --tray"; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\MDim.exe"; Description: "Launch MDim now"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}"
