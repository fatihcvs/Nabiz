#ifndef InputDir
  #define InputDir "bin"
#endif
#define BuildVersion GetVersionNumbersString(InputDir + "\Nabiz-dev.exe")
[Setup]
AppId=Nabiz.Desktop.fatihcvs
AppName=Nabız
AppPublisher=fatihcvs
AppPublisherURL=https://github.com/fatihcvs/Nabiz
AppSupportURL=https://github.com/fatihcvs/Nabiz/issues
AppUpdatesURL=https://github.com/fatihcvs/Nabiz/releases/latest
AppVersion={#BuildVersion}
AppVerName=Nabız {#BuildVersion}
VersionInfoVersion={#BuildVersion}
VersionInfoCompany=fatihcvs
VersionInfoDescription=Nabız Setup
AppMutex=Local\NabizDesktopStable
DefaultDirName={localappdata}\Programs\Nabiz\Desktop
PrivilegesRequired=lowest
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=no
DisableWelcomePage=yes
AllowNoIcons=yes
OutputDir=dist
OutputBaseFilename=Nabiz-Setup
SetupIconFile=Nabiz.ico
UninstallDisplayIcon={app}\Nabiz.exe
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
WizardStyle=modern
CloseApplications=no
RestartApplications=no
Compression=lzma2
SolidCompression=yes
ShowLanguageDialog=no
LanguageDetectionMethod=uilanguage
[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
[Files]
Source: "{#InputDir}\Nabiz-dev.exe"; DestDir: "{app}"; DestName: "Nabiz.exe"
[Icons]
Name: "{userprograms}\Nabız"; Filename: "{app}\Nabiz.exe"; WorkingDir: "{app}"
[Run]
Filename: "{app}\Nabiz.exe"; Description: "{cm:LaunchProgram,Nabız}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Nabiz.exe"; Flags: nowait; Check: RelaunchAfterUpdate
[Code]
function RelaunchAfterUpdate: Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:NABIZUPDATE|0}') = '1');
end;
