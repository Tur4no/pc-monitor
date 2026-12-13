; Instalador de PC Monitor (Inno Setup 6 o 7). Lo compila instalador.ps1, que define Origen, Salida y Version.
; (Guardado en UTF-8 con BOM para que Inno lea bien los acentos.)

[Setup]
AppId={{7B0E5C1A-3F4D-4E8B-9C2A-5D1F6A8B4C90}
AppName=PC Monitor
AppVersion={#Version}
AppPublisher=Tur4no
DefaultDirName={autopf}\PC Monitor
DisableDirPage=no
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Todo lo nuestro queda en la carpeta elegida: el desinstalador también, dentro de bin.
UninstallFilesDir={app}\bin
UninstallDisplayIcon={app}\PcMonitor.exe
; La app crea este mutex: así se pide cerrarla antes de instalar o desinstalar.
AppMutex=PcMonitor.Running
OutputDir={#Salida}
OutputBaseFilename=PC-Monitor-Setup-{#Version}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "escritorio"; Description: "Crear un acceso directo en el escritorio"

[Files]
; Datos no se incluye: es de cada usuario, y una actualización o desinstalación no la toca.
Source: "{#Origen}\PcMonitor.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Origen}\bin\*"; DestDir: "{app}\bin"; Flags: ignoreversion recursesubdirs
Source: "{#Origen}\Instrumentos\*"; DestDir: "{app}\Instrumentos"; Flags: ignoreversion
Source: "{#Origen}\Skins\*"; DestDir: "{app}\Skins"; Flags: ignoreversion
Source: "{#Origen}\Textos\*"; DestDir: "{app}\Textos"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\PC Monitor"; Filename: "{app}\PcMonitor.exe"
Name: "{autodesktop}\PC Monitor"; Filename: "{app}\PcMonitor.exe"; Tasks: escritorio

[Run]
; La app corre como administrador: nadie sin ese permiso tiene que poder cambiar sus archivos,
; tampoco si se instala en otro disco. Se usan SID para que valga en Windows en cualquier idioma.
Filename: "{sys}\icacls.exe"; Parameters: """{app}"" /inheritance:r /grant:r *S-1-5-18:(OI)(CI)F *S-1-5-32-544:(OI)(CI)F *S-1-5-32-545:(OI)(CI)RX"; Flags: runhidden
Filename: "{app}\PcMonitor.exe"; Description: "Abrir PC Monitor"; Flags: postinstall nowait skipifsilent shellexec

[UninstallRun]
; Lo que la app crea fuera de su carpeta.
Filename: "{sys}\schtasks.exe"; Parameters: "/delete /tn ""PC Monitor"" /f"; Flags: runhidden; RunOnceId: "Tarea"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""PC Monitor"""; Flags: runhidden; RunOnceId: "Firewall"

[Code]
// Como se cambian los permisos de la carpeta entera, no se acepta una que ya tenga otras cosas.
function NextButtonClick(CurPageID: Integer): Boolean;
var
  Dir: String;
  Find: TFindRec;
  Ocupada: Boolean;
begin
  Result := True;
  if CurPageID <> wpSelectDir then exit;
  Dir := RemoveBackslashUnlessRoot(WizardDirValue);
  if FileExists(Dir + '\PcMonitor.exe') or FileExists(Dir + '\Datos\layout.json') then exit;
  Ocupada := False;
  if FindFirst(Dir + '\*', Find) then
  try
    repeat
      if (Find.Name <> '.') and (Find.Name <> '..') then Ocupada := True;
    until Ocupada or not FindNext(Find);
  finally
    FindClose(Find);
  end;
  if Ocupada or (Length(Dir) <= 3) then
  begin
    MsgBox('Elegí una carpeta vacía o nueva, por ejemplo ...\PC Monitor. Esa tiene otros archivos.', mbError, MB_OK);
    Result := False;
  end;
end;
