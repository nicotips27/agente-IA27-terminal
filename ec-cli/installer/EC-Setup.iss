; EC-Setup.iss - Instalador de EC CLI (Estalingrado Corp)
; Compilar con: scripts\Build-Installer.ps1 (o ISCC.exe installer\EC-Setup.iss)
; Instalacion por usuario (sin admin), estructura:
;   {autopf}\EC CLI\          <- workspace del agente
;   {autopf}\EC CLI\ec-cli\   <- aplicacion

#define MyAppName "EC CLI"
#define MyAppVersion "0.3.0"
#define MyAppPublisher "Estalingrado Corp"
#define MyAppExeName "EC.GUI.exe"

[Setup]
AppId={{8F4C62A1-EC27-4A10-9B3C-EC01A27D0001}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\EC CLI
DisableDirPage=no
DefaultGroupName=EC CLI
DisableProgramGroupPage=no
OutputDir=..\dist
OutputBaseFilename=EC-CLI-Setup-{#MyAppVersion}
SetupIconFile=..\src\launcher\ec-gui.ico
UninstallDisplayIcon={app}\ec-cli\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=6.1sp1
ShowLanguageDialog=no

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; Todo el proyecto menos modelos (22 GB), logs, sesion y archivos de desarrollo.
; Los modelos se descargan desde la propia app (Configuracion > Modelos).
Source: "..\*"; DestDir: "{app}\ec-cli"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "models\*,*.log,data\ui-state.json,data\sessions\*,data\snapshots\*,data\browser\*,tests\*,docs\*,obsidian\*,.git\*,.opencode\*,.ec\*,__pycache__\*,*.bak,CHAT_*,installer\*,dist\*,diseño.txt,ESTADO_REINICIO.md,MEJORAS_VISIBLES.txt,README.md,.gitattributes"
; La base de conocimiento local se incluye aparte (funciona offline desde el primer uso).
Source: "..\data\knowledge\*"; DestDir: "{app}\ec-cli\data\knowledge"; Flags: ignoreversion recursesubdirs createallsubdirs
; Documentacion de usuario.
Source: "..\README.md"; DestDir: "{app}\ec-cli"; Flags: ignoreversion

[Icons]
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\ec-cli\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{autodesktop}\{#MyAppName} - Consola"; Filename: "{app}\ec-cli\EC.cmd"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{group}\{#MyAppName}"; Filename: "{app}\ec-cli\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{group}\{#MyAppName} - Consola"; Filename: "{app}\ec-cli\EC.cmd"; WorkingDir: "{app}"
Name: "{group}\Desinstalar {#MyAppName}"; Filename: "{uninstallexe}"

[Run]
Filename: "{app}\ec-cli\{#MyAppExeName}"; WorkingDir: "{app}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent