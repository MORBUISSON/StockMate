; Compiled by build.ps1. Installs for the current user only: no administrator rights needed.
#define Source "..\dist\Stockmate"
#define Version GetVersionNumbersString(Source + "\Stockmate.exe")

[Setup]
AppId={{6B0D5C1E-3C1B-4E0A-9A7C-5B7C0C6E51F4}
AppName=Stockmate
AppVersion={#Version}
AppVerName=Stockmate
AppPublisher=Stockmate
VersionInfoVersion={#Version}
DefaultDirName={autopf}\Stockmate
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
AppMutex=Stockmate.SingleInstance
OutputDir=..\dist
OutputBaseFilename=Stockmate-Setup
SetupIconFile=..\src\Stockmate.UI\Assets\Stockmate.ico
UninstallDisplayIcon={app}\Stockmate.exe
WizardStyle=modern
Compression=lzma2/fast
SolidCompression=yes

[Languages]
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Stockmate"; Filename: "{app}\Stockmate.exe"
Name: "{autodesktop}\Stockmate"; Filename: "{app}\Stockmate.exe"; Tasks: desktopicon

[Registry]
; Written by the application when "Start with Windows" is turned on; removed with it.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Stockmate"; Flags: dontcreatekey uninsdeletevalue

[Run]
Filename: "{app}\Stockmate.exe"; Description: "{cm:LaunchProgram,Stockmate}"; Flags: nowait postinstall skipifsilent
