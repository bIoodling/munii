#ifndef ReleaseVersion
  #define ReleaseVersion "1.0.0"
#endif

[Setup]
AppId=munii-tweaks
AppName=munii tweaks
AppVersion={#ReleaseVersion}
AppVerName=munii tweaks
DefaultDirName={localappdata}\Programs\munii
DefaultGroupName=munii tweaks
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\out\release
OutputBaseFilename=munii-setup
UninstallDisplayIcon={app}\munii.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Files]
Source: "..\out\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\munii tweaks"; Filename: "{app}\munii.exe"

[Run]
Filename: "{app}\munii.exe"; Description: "Launch munii tweaks"; Flags: nowait postinstall skipifsilent
