; ScriptIX Windows installer (Inno Setup 6)
; Built by tools\build-release.ps1, which passes the version and the folder of the published files:
;   ISCC.exe /DAppVersion=2.10.0 /DSourceDir=..\out\portable /DOutputDir=..\out installer\ScriptIX.iss

#ifndef AppVersion
  #define AppVersion "2.10.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\out\portable"
#endif
#ifndef OutputDir
  #define OutputDir "..\out"
#endif

[Setup]
AppId={{6C1F4E2B-5B0A-4C8E-9D7E-2F3A9B1C5D40}
AppName=ScriptIX
AppVersion={#AppVersion}
AppVerName=ScriptIX {#AppVersion}
AppPublisher=ScriptIX
AppComments=Shell script maker and server automation for AIX, Linux and UNIX: your own scripts, CIS and SCAP checks and fixes, on one server or many
DefaultDirName={autopf}\ScriptIX
DefaultGroupName=ScriptIX
DisableProgramGroupPage=yes
; Installs for the current user without administrator rights; the user can choose "all users" in the first dialog.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir={#OutputDir}
OutputBaseFilename=ScriptIX-{#AppVersion}-setup-win-x64
SetupIconFile=..\src\ScriptIX.App\ScriptIX.ico
UninstallDisplayIcon={app}\ScriptIX.exe
UninstallDisplayName=ScriptIX {#AppVersion}
LicenseFile=..\LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ChangesEnvironment=yes
CloseApplications=yes
VersionInfoVersion={#AppVersion}
VersionInfoProductName=ScriptIX
VersionInfoDescription=ScriptIX {#AppVersion} setup

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked
Name: "addtopath"; Description: "Add scriptix-cli to PATH (use it from any command prompt)"; GroupDescription: "Command line:"; Flags: unchecked

[Files]
Source: "{#SourceDir}\ScriptIX.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\scriptix-cli.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\NOTICE"; DestDir: "{app}"; DestName: "NOTICE.txt"; Flags: ignoreversion
Source: "..\docs\guide.html"; DestDir: "{app}\docs"; Flags: ignoreversion
Source: "..\samples\*"; DestDir: "{app}\samples"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\ScriptIX"; Filename: "{app}\ScriptIX.exe"
Name: "{group}\ScriptIX guide"; Filename: "{app}\docs\guide.html"
Name: "{group}\Uninstall ScriptIX"; Filename: "{uninstallexe}"
Name: "{autodesktop}\ScriptIX"; Filename: "{app}\ScriptIX.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\ScriptIX.exe"; Description: "Start ScriptIX"; Flags: nowait postinstall skipifsilent

[Registry]
; PATH entry for scriptix-cli, only when the task is chosen. Per-user install: HKCU; all-users install: HKLM.
Root: HKA; Subkey: "{code:EnvKey}"; ValueType: expandsz; ValueName: "Path"; ValueData: "{olddata};{app}"; Tasks: addtopath; Check: NeedsAddPath(ExpandConstant('{app}'))

[Code]
function EnvKey(Param: String): String;
begin
  if IsAdminInstallMode then
    Result := 'SYSTEM\CurrentControlSet\Control\Session Manager\Environment'
  else
    Result := 'Environment';
end;

function NeedsAddPath(Dir: String): Boolean;
var
  Paths: String;
  RootKey: Integer;
begin
  if IsAdminInstallMode then RootKey := HKEY_LOCAL_MACHINE else RootKey := HKEY_CURRENT_USER;
  if not RegQueryStringValue(RootKey, EnvKey(''), 'Path', Paths) then
  begin
    Result := True;
    exit;
  end;
  Result := Pos(';' + Uppercase(Dir) + ';', ';' + Uppercase(Paths) + ';') = 0;
end;

procedure RemoveFromPath(Dir: String);
var
  Paths: String;
  P: Integer;
  RootKey: Integer;
begin
  if IsAdminInstallMode then RootKey := HKEY_LOCAL_MACHINE else RootKey := HKEY_CURRENT_USER;
  if not RegQueryStringValue(RootKey, EnvKey(''), 'Path', Paths) then exit;
  P := Pos(';' + Uppercase(Dir), Uppercase(Paths));
  if P > 0 then
  begin
    Delete(Paths, P, Length(Dir) + 1);
    RegWriteExpandStringValue(RootKey, EnvKey(''), 'Path', Paths);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    RemoveFromPath(ExpandConstant('{app}'));
end;
