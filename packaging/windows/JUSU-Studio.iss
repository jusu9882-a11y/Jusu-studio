#define MyAppName "JUSU Studio"
#define MyAppExeName "JUSU.Studio.App.exe"
#ifndef MyAppVersion
  #define MyAppVersion "0.1.0-preview"
#endif

[Setup]
AppId={{A68E53C9-8B6A-4F37-9A77-9F9D5F40B21D}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=JUSU TECH TEAM
DefaultDirName={autopf}\JUSU Studio
DefaultGroupName=JUSU Studio
DisableProgramGroupPage=yes
PrivilegesRequired=admin
OutputDir=..\..\installer-output
OutputBaseFilename=JUSU-Studio-Setup-{#MyAppVersion}-win-x64
ArchitecturesInstallIn64BitMode=x64
ArchitecturesAllowed=x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}
SetupLogging=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\JUSU Studio"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\JUSU Studio"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch JUSU Studio"; Flags: postinstall nowait skipifsilent
