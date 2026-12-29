// The update from the program itself (UpdateService.Arguments): /HUBBYUPDATE=<the running Hubby.exe, before 0.1.8.1 EdgeMixer.exe>, without a window.
// Setup waits until that program has closed, and in the end starts the new one, or the same one if nothing was installed.
// Mutex: the one the program holds while it runs.

[Run]
Filename: "{app}\{#Exe}"; Flags: nowait; Check: Updating

[Code]
var
  Installed: Boolean;

function Running: String;
begin
  Result := ExpandConstant('{param:HUBBYUPDATE|}');
end;

function Updating: Boolean;
begin
  Result := Running <> '';
end;

// Windows lets nobody write to a program that still runs. Nothing is written here.
function Free(FileName: String): Boolean;
var
  F: TFileStream;
begin
  Result := not FileExists(FileName);
  if Result then exit;
  try
    F := TFileStream.Create(FileName, fmOpenReadWrite or fmShareExclusive);
    F.Free;
    Result := True;
  except
  end;
end;

function InitializeSetup: Boolean;
var
  I: Integer;
begin
  Result := True;
  if not Updating then exit;
  for I := 1 to 150 do
  begin
    Result := not CheckForMutexes('{#Mutex}') and Free(Running);
    if Result then exit;
    Sleep(200);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then Installed := True;
end;

procedure DeinitializeSetup;
var
  Code: Integer;
begin
  if not Installed then PutBack;
  if Updating and not Installed and not CheckForMutexes('{#Mutex}') and FileExists(Running) then
    Exec(Running, '', ExtractFileDir(Running), SW_SHOWNORMAL, ewNoWait, Code);
end;
