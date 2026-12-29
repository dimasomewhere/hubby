; Installer of Hubby for one user, without administrator rights. Built by build.ps1.
; TRY makes a copy of its own for a check: it does not touch the running Hubby, its shortcuts and its autostart entry.
#ifndef Source
  #error Pass /DSource=<folder of the published program>
#endif
#ifndef Version
  #define Version GetVersionNumbersString(AddBackslash(Source) + "Hubby.exe")
#endif
; the program, its name before 0.1.8.1, its mutex, its autostart entry and the folder of its settings; a check passes names of its own.
; Mutex, RunValue and Data keep the first name: so an old and a new copy never run together, Windows remembers whether the user has
; switched the autostart off in Task Manager, and the settings stay where they are.
#ifndef Exe
  #define Exe "Hubby.exe"
  #define OldExe "EdgeMixer.exe"
  #ifdef TRY
    #define Mutex "EdgeMixer.Check"
    #define RunValue "EdgeMixer check"
  #else
    #define Mutex "EdgeMixer.SingleInstance"
    #define RunValue "EdgeMixer"
  #endif
  #define Data "{userappdata}\EdgeMixer"
#endif
#ifdef Id
#elif defined(TRY)
  #define Name "Hubby check"
  #define Id "{{5B0E6C0F-7C1B-4C39-9E0B-6D2B1F0A7E16}"
#else
  #define Name "Hubby"
  #define Id "{{A3D0F6C4-52E7-4B8E-9C35-1E7B64D2F016}"
#endif

[Setup]
AppId={#Id}
AppName={#Name}
AppVersion={#Version}
AppVerName={#Name} {#Version}
AppPublisher=Hubby
VersionInfoVersion={#Version}
DefaultDirName={autopf}\{#Name}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
DisableProgramGroupPage=yes
DisableDirPage=no
#ifndef TRY
AppMutex={code:HeldBy}
#endif
ShowLanguageDialog=auto
SetupIconFile=..\src\App\app.ico
WizardSmallImageFile=hubby.png
UninstallDisplayIcon={app}\{#Exe}
UninstallDisplayName={#Name}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
OutputBaseFilename={#Name}-{#Version}-x64-setup

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "it"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "ar"; MessagesFile: "compiler:Languages\Arabic.isl"
Name: "zh"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "ja"; MessagesFile: "compiler:Languages\Japanese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[UninstallDelete]
; normally gone right after an update, see keep.iss
Type: filesandordirs; Name: "{app}\previous"

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
#ifndef TRY
Name: "{autoprograms}\{#Name}"; Filename: "{app}\{#Exe}"; Check: Shortcut('{autoprograms}\{#Name}')
Name: "{autodesktop}\{#Name}"; Filename: "{app}\{#Exe}"; Tasks: desktopicon; Check: Shortcut('{autodesktop}\{#Name}')
#endif

[Run]
Filename: "{app}\{#Exe}"; Description: "{cm:LaunchProgram,{#Name}}"; Flags: nowait postinstall skipifsilent; Check: not Over

#include "keep.iss"
#include "update.iss"
#include "over.iss"
#include "renamed.iss"

[Code]
// Nothing is removed under a running Hubby: the uninstaller does not look at AppMutex when it comes from [Code].
function InitializeUninstall: Boolean;
begin
  Result := True;
  while Result and CheckForMutexes('{#Mutex}') do
    Result := SuppressibleMsgBox(FmtMessage(SetupMessage(msgUninstallAppRunningError), ['{#Name}']), mbError, MB_OKCANCEL, IDCANCEL) = IDOK;
end;

// The autostart entry goes with the program, but only if it starts this very copy. The settings stay.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Entry: String;
begin
  if (CurUninstallStep = usPostUninstall)
     and RegQueryStringValue(HKEY_CURRENT_USER, RunKey, '{#RunValue}', Entry)
     and IsHere(RemoveQuotes(Entry)) then
    RegDeleteValue(HKEY_CURRENT_USER, RunKey, '{#RunValue}');
end;
