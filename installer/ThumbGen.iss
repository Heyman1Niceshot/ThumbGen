; ThumbGen installer (Inno Setup 6)
;
; Build with build-installer.cmd in the repository root. It builds Release with MSBuild,
; stages the default template into Output\InstallerStaging and then runs ISCC on this file.
; Output: release\ThumbGen-<version>-Setup.exe
;
; Upgrades: installs into the same folder as earlier ThumbGen installs
; (C:\Program Files (x86)\ThumbGen) and replaces only the program files. Everything the user
; can change (ThumbGen.tgp, Profiles, Templates, Layouts, Scripts, ApiKeys.xml,
; SheetAdjustments, Gallery) is installed only if missing and is never removed by the uninstaller.

#define MyAppName "ThumbGen"
#ifndef MyAppVersion
  #define MyAppVersion "1.5.0"
#endif
#define MyAppPublisher "ThumbGen (community fork)"
#define MyAppURL "https://github.com/Heyman1Niceshot/ThumbGen"
#define MyAppExeName "ThumbGen.exe"
#define BuildDir "..\Output\Release"
#define StagingDir "..\Output\InstallerStaging"
#define PresetsDir "..\ThumbGen\Presets"

[Setup]
AppId={{6F1C2B7E-4A3D-4E8B-9C51-2D7A0E3F8B64}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
VersionInfoVersion={#MyAppVersion}.0
VersionInfoProductName={#MyAppName}
DefaultDirName={autopf32}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
UsePreviousAppDir=yes
PrivilegesRequired=admin
; lets a test run install into a folder without UAC: Setup.exe /CURRENTUSER /DIR="..."
PrivilegesRequiredOverridesAllowed=commandline
OutputDir=..\release
OutputBaseFilename=ThumbGen-{#MyAppVersion}-Setup
SetupIconFile=..\ThumbGen\ThumbGen.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName} {#MyAppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
MinVersion=6.1sp1
CloseApplications=yes
CloseApplicationsFilter=*.exe,*.dll
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Dirs]
; ThumbGen keeps its settings, profiles, templates and logs next to ThumbGen.exe,
; so normal (non-admin) users need write access to the program folder.
Name: "{app}"; Permissions: users-modify
Name: "{app}\Profiles"; Flags: uninsneveruninstall
Name: "{app}\Templates"; Flags: uninsneveruninstall
Name: "{app}\Layouts"; Flags: uninsneveruninstall
Name: "{app}\Layouts\MainPage"; Flags: uninsneveruninstall
Name: "{app}\Layouts\MovieResults"; Flags: uninsneveruninstall
Name: "{app}\Scripts"; Flags: uninsneveruninstall
Name: "{app}\Gallery"; Flags: uninsneveruninstall

[Files]
; ---- program files (always replaced on upgrade, removed on uninstall) ----
Source: "{#BuildDir}\ThumbGen.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\ThumbGen.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\ThumbGen.Core.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\ThumbGen.Renderer.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\AvalonDock.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\CookComputing.XmlRpcV2.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\DiffieHellman.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\DiscUtils.Common.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\DiscUtils.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\Fluent.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\Ionic.Zip.Reduced.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\Newtonsoft.Json.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\NLog.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\Org.Mentalis.Security.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\RestSharp.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\Tamir.SharpSSH.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\WatTmdb.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "README.txt"; DestDir: "{app}"; Flags: ignoreversion

; ---- defaults the user may edit: only installed when missing, never uninstalled ----
Source: "{#PresetsDir}\*.tgp"; DestDir: "{app}\Profiles"; Flags: onlyifdoesntexist uninsneveruninstall
Source: "{#PresetsDir}\scripts.xml"; DestDir: "{app}\Scripts"; Flags: onlyifdoesntexist uninsneveruninstall
Source: "{#StagingDir}\Templates\*"; DestDir: "{app}\Templates"; Flags: onlyifdoesntexist uninsneveruninstall recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

[Code]
const
  DotNetDownloadUrl = 'https://dotnet.microsoft.com/download/dotnet-framework/net48';
  DotNet48Release = 528040;

function IsDotNet48Installed(): Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release)
            and (Release >= DotNet48Release);
end;

function InitializeSetup(): Boolean;
var
  ErrorCode: Integer;
begin
  Result := True;
  if IsDotNet48Installed() then
    Exit;

  if WizardSilent() then
  begin
    Log('.NET Framework 4.8 is missing. Download: ' + DotNetDownloadUrl);
    SuppressibleMsgBox('ThumbGen needs Microsoft .NET Framework 4.8, which is not installed on this PC.' + #13#10#13#10 +
      'Download it free from Microsoft:' + #13#10 + DotNetDownloadUrl, mbCriticalError, MB_OK, IDOK);
    Result := False;
    Exit;
  end;

  if MsgBox('ThumbGen needs Microsoft .NET Framework 4.8, which is not installed on this PC.' + #13#10#13#10 +
     'Click Yes to open the free Microsoft download page:' + #13#10 + DotNetDownloadUrl + #13#10#13#10 +
     'Install it (choose "Runtime"), restart if asked, then run this ThumbGen setup again.' + #13#10#13#10 +
     'Tip: press Ctrl+C now to copy this message, including the link.',
     mbError, MB_YESNO) = IDYES then
    ShellExec('open', DotNetDownloadUrl, '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
  Result := False;
end;
