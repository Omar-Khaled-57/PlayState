#define AppName "PlayState"

#ifndef AppVersion
  #define AppVersion "0.2.2"
#endif

#ifndef PublishDir
  #define PublishDir "..\artifacts\publish\win-x64"
#endif

#ifndef OutputDir
  #define OutputDir "..\artifacts\installer"
#endif

[Setup]
AppId={{CCB6F827-06D0-4144-BC7A-8CA81F72F2D7}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=OmarKhaled
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
OutputDir={#OutputDir}
OutputBaseFilename=PlayState-Setup-{#AppVersion}-win-x64
SetupIconFile=..\src\PlayState.App\Assets\playstate.ico
UninstallDisplayIcon={app}\PlayState.App.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\PlayState.App.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\PlayState.App.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\PlayState.App.exe"; Description: "Launch PlayState"; Flags: postinstall nowait skipifsilent
