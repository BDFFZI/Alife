;==========================================================
; Alife.Client Inno Setup 脚本
; 用法：iscc Alife.Client.Setup.iss /dMyAppVersion=4.6.1 /dMyOutputDir="..."
;==========================================================

#ifndef MyAppVersion
#define MyAppVersion "0.0.0"
#endif
#ifndef MyOutputDir
#define MyOutputDir "C:\Users\13309\Desktop\Alife.OfficialPluginStorage"
#endif
#ifndef MySourceDir
#define MySourceDir "C:\Users\13309\Desktop\Shared\Alife\Outputs\Alife.Client"
#endif

[Setup]
AppName=Alife.Client
AppId=Alife.Client
AppVersion={#MyAppVersion}
AppPublisher=Alife官方
AppSupportURL=https://github.com/BDFFZI/Alife
DefaultDirName={commonpf}\Alife\Alife.Client
UsePreviousAppDir=yes
UsePreviousGroup=yes
DisableDirPage=auto
DisableProgramGroupPage=auto
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DefaultGroupName=Alife
AllowNoIcons=yes
LicenseFile=
OutputDir={#MyOutputDir}
OutputBaseFilename=Alife.Client.Windows
Compression=lzma
SolidCompression=yes
PrivilegesRequired=admin
CloseApplications=yes
RestartApplications=no
Uninstallable=yes
CreateUninstallRegKey=yes
ChangesAssociations=yes

[Languages]
Name: "chinese"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Files]
Source: "{#MySourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Alife"; Filename: "{app}\Alife.Client.Windows.exe"
Name: "{group}\卸载 Alife"; Filename: "{uninstallexe}"
Name: "{commondesktop}\Alife"; Filename: "{app}\Alife.Client.Windows.exe"; Check: IsFirstInstall

[Run]
Filename: "{app}\Alife.Client.Windows.exe"; Description: "启动 Alife.Client"; Flags: nowait postinstall

[Code]
var
  IsUpgrade: Boolean;

function InitializeSetup(): Boolean;
var
  UninstallKey: String;
  InstallLocation: String;
begin
  UninstallKey := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\Alife.Client_is1';
  IsUpgrade :=
    RegQueryStringValue(HKLM, UninstallKey, 'InstallLocation', InstallLocation) or
    RegQueryStringValue(HKCU, UninstallKey, 'InstallLocation', InstallLocation);
  Result := True;
end;

function IsFirstInstall(): Boolean;
begin
  Result := IsUpgrade = False;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := IsUpgrade and
    ((PageID = wpWelcome) or
     (PageID = wpSelectDir) or
     (PageID = wpSelectProgramGroup) or
     (PageID = wpSelectTasks) or
     (PageID = wpReady));
end;

