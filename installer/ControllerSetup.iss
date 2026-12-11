#define AppName "Karaoke Lighting Controller"
#ifndef AppVersion
  #define AppVersion "0.3.17"
#endif
#define Publisher "Karaoke Lighting"
#define AppExeName "KaraokeLightingController.exe"

[Setup]
AppId={{7B23851B-89BB-45B6-B38E-6A44F19BC6B7}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#Publisher}
DefaultDirName={localappdata}\Programs\Karaoke Lighting Controller
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\artifacts\installer
OutputBaseFilename=KaraokeLightingController-{#AppVersion}-win-x64-setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
UninstallDisplayIcon={app}\{#AppExeName}
VersionInfoVersion={#AppVersion}
VersionInfoCompany={#Publisher}
VersionInfoDescription={#AppName} installer

[Files]
Source: "..\artifacts\controller\win-x64\KaraokeLightingController.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\artifacts\controller\win-x64\lighting-settings.json"; DestDir: "{localappdata}\KaraokeLighting\Controller"; Flags: onlyifdoesntexist uninsneveruninstall
Source: "..\docs\CONTROLLER-DEPLOYMENT.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\docs\USER-SETUP-GUIDE.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\docs\USER-MANUAL.md"; DestDir: "{app}"; Flags: ignoreversion

[Dirs]
Name: "{localappdata}\KaraokeLighting\Controller"; Flags: uninsneveruninstall

[Icons]
Name: "{group}\Controller log and settings folder"; Filename: "{localappdata}\KaraokeLighting\Controller"
Name: "{group}\Deployment guide"; Filename: "{app}\CONTROLLER-DEPLOYMENT.md"
Name: "{group}\User setup guide"; Filename: "{sys}\notepad.exe"; Parameters: """{app}\USER-SETUP-GUIDE.md"""
Name: "{group}\User manual"; Filename: "{sys}\notepad.exe"; Parameters: """{app}\USER-MANUAL.md"""
Name: "{group}\Uninstall {#AppName}"; Filename: "{uninstallexe}"

[Tasks]
Name: "openconfig"; Description: "Open the lighting settings after installation"; Flags: unchecked
Name: "openguide"; Description: "Open the setup guide after installation"

[Run]
Filename: "{sys}\notepad.exe"; Parameters: """{localappdata}\KaraokeLighting\Controller\lighting-settings.json"""; Description: "Open lighting settings"; Tasks: openconfig; Flags: postinstall nowait skipifsilent
Filename: "{sys}\notepad.exe"; Parameters: """{app}\USER-SETUP-GUIDE.md"""; Description: "Open setup guide"; Tasks: openguide; Flags: postinstall nowait skipifsilent
