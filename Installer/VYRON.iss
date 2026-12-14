#define MyAppName "VYRON"
#define MyAppVersion "1.0.12"
#define MyAppPublisher "VYRON contributors"
#define MyAppExeName "VYRON.exe"

[Setup]
AppId={{B8C7F0D1-4C0E-4C66-9B45-6CE0A9A2B7F1}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\VYRON
DefaultGroupName=VYRON
OutputDir=..\publish\Installer
OutputBaseFilename=VYRON-{#MyAppVersion}-Setup
Compression=lzma2
SolidCompression=yes
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
UninstallDisplayIcon={app}\VYRON.exe
WizardStyle=modern
SetupIconFile=..\VYRON.ico

[Files]
Source: "..\publish\Package\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{group}\VYRON"; Filename: "{app}\VYRON.exe"; IconFilename: "{app}\VYRON.ico"
Name: "{commondesktop}\VYRON"; Filename: "{app}\VYRON.exe"; IconFilename: "{app}\VYRON.ico"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Crear acceso directo en el escritorio"; GroupDescription: "Accesos directos:"

[Run]
Filename: "{app}\VYRON.exe"; Description: "Iniciar VYRON"; Flags: nowait postinstall skipifsilent
