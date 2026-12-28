[Setup]
AppId={{7A9B4D21-5F84-4C32-B9B5-8C4B6A120E11}
AppName=Khmer Date & Time
AppVersion=1.3.0
AppPublisher=KhmerUtility
DefaultDirName={localappdata}\Programs\KhmerDateTimeTray
DefaultGroupName=Khmer Date & Time
PrivilegesRequired=lowest
SetupIconFile=Assets\app.ico
UninstallDisplayIcon={app}\KhmerDateTimeTray.exe
OutputDir=dist-installer
OutputBaseFilename=KhmerDateTime-Setup
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Tasks]
Name: "autostart"; Description: "Launch automatically when Windows starts"; GroupDescription: "Additional options:"

[Files]
Source: "publish\KhmerDateTimeTray.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "Assets\app.ico"; DestDir: "{app}\Assets"; Flags: ignoreversion

[Icons]
Name: "{group}\Khmer Date & Time"; Filename: "{app}\KhmerDateTimeTray.exe"
Name: "{group}\Uninstall Khmer Date & Time"; Filename: "{uninstallexe}"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "KhmerDateTimeTray"; ValueData: """{app}\KhmerDateTimeTray.exe"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\KhmerDateTimeTray.exe"; Description: "Launch Khmer Date & Time now"; Flags: nowait postinstall skipifsilent
