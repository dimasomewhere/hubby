[Run]
; Setup over a Hubby that is on this computer already: one window with one button, no folder, no shortcuts to choose.
; "Already here" is the installed one, or a copy that runs or starts with Windows from a folder of its own.
; The update from the program itself (update.iss) goes past all of this.
; Exe, Mutex, RunValue and Data (the folder of the settings) come from hubby.iss.
Filename: "{app}\{#Exe}"; Flags: nowait skipifsilent; Check: Over

[CustomMessages]
#include "over-messages.iss"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\';
  WM_QUERYENDSESSION = $0011;
  ENDSESSION_CLOSEAPP = 1;
  SMTO_ABORTIFHUNG = 2;
  PROCESS_QUERY_LIMITED_INFORMATION = $1000;
  BM_CLICK = $00F5;

var
  Shown: Boolean;       // the wizard is there: from now on Setup closes Hubby itself
  Lang: String;         // of the window, a code from [Languages]
  Found: String;        // the version that is here, '' if none
  Loose: Boolean;       // it is not installed, it only runs from a folder
  LooseExe: String;     // that copy
  Closed: String;       // the program Setup has closed
  Done: Boolean;
  Running_: array of String;
  Ask: Boolean;         // the walk over the windows also asks them to end

function EnumWindows(Proc: NativeInt; Param: NativeInt): BOOL; external 'EnumWindows@user32.dll stdcall';
function GetWindowThreadProcessId(Wnd: HWND; var Pid: DWORD): DWORD; external 'GetWindowThreadProcessId@user32.dll stdcall';
function OpenProcess(Access: DWORD; Inherit: BOOL; Pid: DWORD): THandle; external 'OpenProcess@kernel32.dll stdcall';
function CloseHandle(H: THandle): BOOL; external 'CloseHandle@kernel32.dll stdcall';
function QueryFullProcessImageName(H: THandle; Flags: DWORD; Name: String; var Size: DWORD): BOOL; external 'QueryFullProcessImageNameW@kernel32.dll stdcall';
function SendMessageTimeout(Wnd: HWND; Msg: UINT; W, L: NativeInt; Flags, Timeout: UINT; var Answer: NativeInt): NativeInt; external 'SendMessageTimeoutW@user32.dll stdcall';

function ProgramOf(Wnd: HWND): String;
var
  Pid, Size: DWORD;
  H: THandle;
begin
  Result := '';
  GetWindowThreadProcessId(Wnd, Pid);
  H := OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, False, Pid);
  if H = 0 then exit;
  Size := 1024;
  Result := StringOfChar(' ', Size);
  if QueryFullProcessImageName(H, 0, Result, Size) then SetLength(Result, Size) else Result := '';
  CloseHandle(H);
end;

// Its file, under the name of today or the one before 0.1.8.1.
function IsHubby(FileName: String): Boolean;
begin
  FileName := ExtractFileName(FileName);
  Result := (CompareText(FileName, '{#Exe}') = 0) or (CompareText(FileName, '{#OldExe}') = 0);
end;

function EachWindow(Wnd: HWND; Param: NativeInt): BOOL;
var
  Name: String;
  I: Integer;
  Answer: NativeInt;
begin
  Result := True;
  Name := ProgramOf(Wnd);
  if not IsHubby(Name) then exit;
  // the same words Windows says at the end of a session: Hubby puts Solo back, saves and leaves
  if Ask then SendMessageTimeout(Wnd, WM_QUERYENDSESSION, 0, ENDSESSION_CLOSEAPP, SMTO_ABORTIFHUNG, 3000, Answer);
  for I := 0 to GetArrayLength(Running_) - 1 do
    if CompareText(Running_[I], Name) = 0 then exit;
  SetArrayLength(Running_, GetArrayLength(Running_) + 1);
  Running_[GetArrayLength(Running_) - 1] := Name;
end;

// The copies of Hubby that run now; with End they are asked to leave.
procedure Look(ToEnd: Boolean);
begin
  SetArrayLength(Running_, 0);
  Ask := ToEnd;
  EnumWindows(CreateCallback(@EachWindow), 0);
end;

// Only a copy that holds the mutex is Hubby at work; a check of the program itself does not hold it.
function CloseHubby: Boolean;
var
  I: Integer;
begin
  Result := not CheckForMutexes('{#Mutex}');
  if Result then exit;
  Look(True);
  if GetArrayLength(Running_) > 0 then Closed := Running_[0];
  for I := 1 to 75 do
  begin
    Result := not CheckForMutexes('{#Mutex}') and ((Closed = '') or Free(Closed));
    if Result then exit;
    Sleep(200);
    // one that has only just started, or a busy computer, may have missed it
    if (I mod 10 = 0) and CheckForMutexes('{#Mutex}') then
    begin
      Look(True);
      if (Closed = '') and (GetArrayLength(Running_) > 0) then Closed := Running_[0];
    end;
  end;
end;

// The program the autostart entry opens.
function Autostarted: String;
begin
  if not RegQueryStringValue(HKEY_CURRENT_USER, RunKey, '{#RunValue}', Result) then Result := '';
  Result := RemoveQuotes(Result);
end;

function VersionOf(FileName: String): String;
begin
  if not (FileExists(FileName) and GetVersionNumbersString(FileName, Result)) then Result := ''
  else if Copy(Result, Length(Result) - 1, 2) = '.0' then Result := Copy(Result, 1, Length(Result) - 2);   // 0.1.7.0 is 0.1.7
end;

procedure FindOld;
var
  Key, Folder: String;
begin
  Key := UninstallKey + ExpandConstant('{#emit SetupSetting("AppId")}') + '_is1';
  if RegQueryStringValue(HKA, Key, 'InstallLocation', Folder) then
  begin
    Found := VersionOf(AddBackslash(Folder) + '{#Exe}');
    if Found = '' then Found := VersionOf(AddBackslash(Folder) + '{#OldExe}');
  end;
  if Found <> '' then exit;
  if CheckForMutexes('{#Mutex}') then
  begin
    Look(False);
    if GetArrayLength(Running_) > 0 then LooseExe := Running_[0];
  end;
  if VersionOf(LooseExe) = '' then LooseExe := Autostarted;
  Found := VersionOf(LooseExe);
  Loose := Found <> '';
end;

// Above zero: the version here is the newer one.
function Compared: Integer;
var
  Old, New: Int64;
begin
  Result := 0;
  if StrToVersion(Found, Old) and StrToVersion('{#Version}', New) then Result := ComparePackedVersion(Old, New);
end;

function Over: Boolean;
begin
  Result := (Found <> '') and not Updating;
end;

// Hubby may speak another language than Windows, and the window goes with Hubby. Setup cannot turn itself round, so with
// Arabic on one side only it stays with Windows.
procedure FindLanguage;
var
  Text: AnsiString;
  Code: String;
  P: Integer;
begin
  Lang := ActiveLanguage;
  if not LoadStringFromFile(ExpandConstant('{#Data}\settings.json'), Text) then exit;
  Code := String(Text);
  P := Pos('"Language"', Code);
  if P = 0 then exit;
  Delete(Code, 1, P + 9);
  Code := Copy(Code, Pos('"', Code) + 1, 2);
  if (Pos('|' + Code + '|', '|en|ru|de|es|fr|it|pt|ar|zh|ja|') > 0) and ((Code = 'ar') = (Lang = 'ar')) then Lang := Code;
end;

<event('InitializeSetup')>
function OverInitializeSetup: Boolean;
begin
  Result := True;
  if Updating then exit;
  FindLanguage;
  FindOld;
  if WizardSilent and (Found <> '') and (Compared > 0) then
  begin
    Log('A newer version is installed: ' + Found);
    Result := False;
  end;
end;

// For AppMutex. Setup itself asks nobody to close Hubby. The uninstaller has a check of its own, in hubby.iss.
function HeldBy(Param: String): String;
begin
  if Shown or Updating then Result := '{#Mutex}' else Result := '';
end;

<event('ShouldSkipPage')>
function OverShouldSkipPage(Page: Integer): Boolean;
begin
  Result := Over and ((Page = wpSelectDir) or (Page = wpSelectTasks));
end;

function Said(Name: String): String;
begin
  Result := FmtMessage(CustomMessage(Lang + '_' + Name), [Found, '{#Version}']);
end;

// From the left edge, in Arabic from the right one.
procedure Place(C: TControl; Left, Width: Integer);
begin
  C.Width := Width;
  if Lang = 'ar' then Left := C.Parent.ClientWidth - Left - Width;
  C.Left := Left;
end;

<event('InitializeWizard')>
procedure OverInitializeWizard;
begin
  Shown := True;
  if Over then WizardForm.Caption := '{#Name}'
  else
  begin   // the icon, not in the very corner
    WizardForm.WizardSmallBitmapImage.Anchors := [akLeft, akTop];
    WizardForm.WizardSmallBitmapImage.Stretch := True;
    WizardForm.WizardSmallBitmapImage.Height := ScaleX(40);
    WizardForm.WizardSmallBitmapImage.Top := (WizardForm.MainPanel.Height - ScaleX(40)) div 2;
    WizardForm.WizardSmallBitmapImage.Width := ScaleX(40);
    WizardForm.WizardSmallBitmapImage.Left := WizardForm.MainPanel.ClientWidth - ScaleX(24 + 40);   // Setup mirrors it itself later
  end;
end;

procedure Wide(Button: TNewButton; Text: String; Right: Integer);
begin
  Button.Caption := Text;
  Button.Width := WizardForm.CalculateButtonWidth([Text]);
  Place(Button, WizardForm.ClientWidth - Right - Button.Width, Button.Width);
end;

// 24 at the edges, 16 between the parts; the window is as high as its words.
procedure Lay(Title, Under, Text: String);
var
  Edge, Icon, Foot, Top: Integer;
begin
  Edge := ScaleX(24);
  Icon := ScaleX(40);
  Foot := WizardForm.ClientHeight - WizardForm.Bevel.Top;
  WizardForm.PageNameLabel.AutoSize := False;
  WizardForm.PageNameLabel.WordWrap := True;
  WizardForm.PageNameLabel.Font.Size := 12;
  WizardForm.PageNameLabel.Caption := Title;
  WizardForm.PageNameLabel.Top := ScaleY(24);
  Place(WizardForm.PageNameLabel, Edge, WizardForm.MainPanel.ClientWidth - 2 * Edge - Icon - ScaleX(16));
  WizardForm.AdjustLabelHeight(WizardForm.PageNameLabel);
  WizardForm.PageDescriptionLabel.AutoSize := False;
  WizardForm.PageDescriptionLabel.Caption := Under;
  WizardForm.PageDescriptionLabel.Top := WizardForm.PageNameLabel.Top + WizardForm.PageNameLabel.Height + ScaleY(4);
  Place(WizardForm.PageDescriptionLabel, Edge, WizardForm.PageNameLabel.Width);
  WizardForm.AdjustLabelHeight(WizardForm.PageDescriptionLabel);
  WizardForm.WizardSmallBitmapImage.Anchors := [akLeft, akTop];
  WizardForm.WizardSmallBitmapImage.Stretch := True;
  WizardForm.WizardSmallBitmapImage.Height := Icon;
  WizardForm.WizardSmallBitmapImage.Top := ScaleY(24);
  Place(WizardForm.WizardSmallBitmapImage, WizardForm.MainPanel.ClientWidth - Edge - Icon, Icon);
  Top := WizardForm.PageDescriptionLabel.Top + WizardForm.PageDescriptionLabel.Height;
  if Top < ScaleY(24) + Icon then Top := ScaleY(24) + Icon;
  WizardForm.MainPanel.Height := Top + ScaleY(16);
  WizardForm.Bevel1.Visible := False;
  WizardForm.InnerNotebook.Top := WizardForm.MainPanel.Height;
  Place(WizardForm.InnerNotebook, Edge, WizardForm.InnerNotebook.Parent.ClientWidth - 2 * Edge);
  WizardForm.ReadyMemo.Visible := False;
  WizardForm.ReadyLabel.AutoSize := False;
  WizardForm.ReadyLabel.Top := 0;
  Place(WizardForm.ReadyLabel, 0, WizardForm.InnerNotebook.Width);
  WizardForm.ReadyLabel.Caption := Text;
  WizardForm.AdjustLabelHeight(WizardForm.ReadyLabel);
  WizardForm.ClientHeight := WizardForm.InnerNotebook.Top + WizardForm.ReadyLabel.Height + ScaleY(24) + Foot;
  WizardForm.InnerNotebook.Height := WizardForm.ReadyLabel.Height + ScaleY(8);
  Log(Format('Window %d x %d, text %d, foot %d', [WizardForm.ClientWidth, WizardForm.ClientHeight, WizardForm.ReadyLabel.Height, Foot]));
end;

<event('CurPageChanged')>
procedure OverCurPageChanged(Page: Integer);
var
  Kind, Under, Text, Cancel: String;
begin
  if not Over then exit;
  if Page = wpReady then
  begin
    if Compared > 0 then Kind := 'Newer' else if (Compared = 0) and not Loose then Kind := 'Same' else Kind := 'Older';
    if Loose then Under := Said('LooseHere') else Under := Said('Here');
    if Kind = 'Newer' then Text := Said('OldFile')
    else
    begin
      Text := Said('Kept');
      if CheckForMutexes('{#Mutex}') then Text := Text + #13#10#13#10 + Said('Closes');
    end;
    if Loose then Text := Text + #13#10#13#10 + Said('LooseStays') + #13#10 + ExtractFileDir(LooseExe);
    Lay(Said(Kind + 'Title'), Under, Text);
    if Kind = 'Newer' then Cancel := Said('Keep') else Cancel := Said('Cancel');
    WizardForm.BackButton.Visible := False;
    Wide(WizardForm.CancelButton, Cancel, ScaleX(24));
    Wide(WizardForm.NextButton, Said(Kind + 'Button'), ScaleX(24 + 8) + WizardForm.CancelButton.Width);
    if Kind = 'Newer' then
    begin
      WizardForm.NextButton.Default := False;
      WizardForm.CancelButton.Default := True;
      WizardForm.ActiveControl := WizardForm.CancelButton;
    end;
  end
  else if Page = wpInstalling then
  begin
    WizardForm.PageNameLabel.Caption := Said('Installing');
    WizardForm.PageDescriptionLabel.Caption := '';
    WizardForm.StatusLabel.Visible := False;
    WizardForm.FilenameLabel.Visible := False;
    WizardForm.ProgressGauge.Top := 0;
    Place(WizardForm.ProgressGauge, 0, WizardForm.InnerNotebook.Width);
    Wide(WizardForm.CancelButton, Said('Cancel'), ScaleX(24));
  end
  else if (Page = wpFinished) and not WizardForm.YesRadio.Visible then
    PostMessage(WizardForm.NextButton.Handle, BM_CLICK, 0, 0);   // Hubby is open again, nothing more to say
end;

<event('CancelButtonClick')>
procedure OverCancelButtonClick(Page: Integer; var Cancel, Confirm: Boolean);
begin
  if Over and (Page = wpReady) then Confirm := False;
end;

<event('NextButtonClick')>
function OverNextButtonClick(Page: Integer): Boolean;
begin
  Result := (Page <> wpReady) or Updating or CloseHubby;
  if not Result then SuppressibleMsgBox(Said('StillRuns'), mbError, MB_OK, IDOK);
end;

// Shortcuts the user has removed do not come back.
function Shortcut(FileName: String): Boolean;
begin
  Result := not Over or Loose or FileExists(ExpandConstant(FileName) + '.lnk');
end;

<event('CurStepChanged')>
procedure OverCurStepChanged(Step: TSetupStep);
var
  Entry: String;
begin
  if Step <> ssPostInstall then exit;
  Done := True;
  if Updating then exit;
  // two copies must not start with Windows: the entry goes over to the installed one
  Entry := Autostarted;
  if (Entry <> '') and IsHubby(Entry) and (CompareText(Entry, ExpandConstant('{app}\{#Exe}')) <> 0) then
    RegWriteStringValue(HKEY_CURRENT_USER, RunKey, '{#RunValue}', '"' + ExpandConstant('{app}\{#Exe}') + '"');
end;

// Closed, but not replaced: it opens again. After a silent one the new version opens instead.
<event('DeinitializeSetup')>
procedure OverDeinitializeSetup;
var
  Code: Integer;
  What: String;
begin
  if not Done then PutBack;
  if (Closed = '') or Updating or (Done and not WizardSilent) then exit;
  if Done then What := ExpandConstant('{app}\{#Exe}') else What := Closed;
  if FileExists(What) and not CheckForMutexes('{#Mutex}') then Exec(What, '', ExtractFileDir(What), SW_SHOWNORMAL, ewNoWait, Code);
end;
