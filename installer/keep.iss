// The program files that are here already are set aside before Setup writes anything, and thrown away when the new ones are in place.
// If Setup is cancelled or fails on the way, they go back, and the Hubby of before works as it did.

[Code]
var
  Kept: Boolean;      // the files are in KeepFolder
  KeptOld: Boolean;   // among them the program under its name before 0.1.8.1

function KeepFolder: String;
begin
  Result := ExpandConstant('{app}\previous');
end;

function IsProgramFile(Name: String): Boolean;
begin
  Name := Lowercase(Name);
  Result := (ExtractFileExt(Name) = '.dll') or (Name = 'createdump.exe')
    or (Pos(Lowercase(ChangeFileExt('{#Exe}', '.')), Name) = 1) or (Pos(Lowercase(ChangeFileExt('{#OldExe}', '.')), Name) = 1);
end;

// Moves the program files; a move inside one disk is a new name, nothing is copied.
function MoveProgram(From, Into: String): Boolean;
var
  Find: TFindRec;
  Names: TStringList;
  I: Integer;
begin
  Result := True;
  Names := TStringList.Create;
  try
    if FindFirst(AddBackslash(From) + '*', Find) then
    try
      repeat
        if (Find.Attributes and FILE_ATTRIBUTE_DIRECTORY = 0) and IsProgramFile(Find.Name) then Names.Add(Find.Name);
      until not FindNext(Find);
    finally
      FindClose(Find);
    end;
    for I := 0 to Names.Count - 1 do
      if not RenameFile(AddBackslash(From) + Names[I], AddBackslash(Into) + Names[I]) then
      begin
        Log('Not moved: ' + AddBackslash(From) + Names[I]);
        Result := False;
      end;
  finally
    Names.Free;
  end;
end;

procedure KeepShortcut(Name, Folder: String; Back: Boolean);
var
  There, Here: String;
begin
  There := ExpandConstant(Folder) + '\{#Name}.lnk';
  Here := AddBackslash(KeepFolder) + Name;
  if Back then
  begin
    if FileExists(Here) then CopyFile(Here, There, False);
  end
  else if FileExists(There) then CopyFile(There, Here, False);
end;

procedure PutBack;
var
  Find: TFindRec;
  Fresh: TStringList;
  I: Integer;
begin
  if not Kept then exit;
  Kept := False;
  // what the new version has left there would stand in the way
  Fresh := TStringList.Create;
  try
    if FindFirst(ExpandConstant('{app}\*'), Find) then
    try
      repeat
        if (Find.Attributes and FILE_ATTRIBUTE_DIRECTORY = 0) and IsProgramFile(Find.Name) then Fresh.Add(Find.Name);
      until not FindNext(Find);
    finally
      FindClose(Find);
    end;
    for I := 0 to Fresh.Count - 1 do DeleteFile(ExpandConstant('{app}\') + Fresh[I]);
  finally
    Fresh.Free;
  end;
#ifndef TRY
  KeepShortcut('menu.lnk', '{autoprograms}', True);
  KeepShortcut('desktop.lnk', '{autodesktop}', True);
#endif
  if MoveProgram(KeepFolder, ExpandConstant('{app}')) then
  begin
    DelTree(KeepFolder, True, True, True);
    Log('The previous version is back');
  end;
end;

// The words are those Windows and Setup use for a file that is held; an update from Hubby itself shows nothing.
<event('PrepareToInstall')>
function KeepPrepareToInstall(var NeedsRestart: Boolean): String;
var
  Whole: Boolean;
begin
  Result := '';
  // Setup was killed on the way the last time: the whole version is the one set aside, not what lies beside it
  Whole := not (FileExists(AddBackslash(KeepFolder) + '{#Exe}') or FileExists(AddBackslash(KeepFolder) + '{#OldExe}'));
  if Whole then
  begin
    if not (FileExists(ExpandConstant('{app}\{#Exe}')) or FileExists(ExpandConstant('{app}\{#OldExe}'))) then exit;   // nothing here yet
    ForceDirectories(KeepFolder);
    Kept := True;
#ifndef TRY
    KeepShortcut('menu.lnk', '{autoprograms}', False);
    KeepShortcut('desktop.lnk', '{autodesktop}', False);
#endif
    if not MoveProgram(ExpandConstant('{app}'), KeepFolder) then
    begin
      PutBack;
      Result := SetupMessage(msgErrorReplacingExistingFile);
      exit;
    end;
  end
  else Kept := True;
  KeptOld := FileExists(AddBackslash(KeepFolder) + '{#OldExe}');
end;

// The new version is in place.
procedure ThrowKept;
var
  I: Integer;
begin
  if not Kept then exit;
  Kept := False;
  for I := 1 to 15 do   // an antivirus may still be looking at it
  begin
    if DelTree(KeepFolder, True, True, True) then exit;
    Sleep(200);
  end;
  Log('Not deleted: ' + KeepFolder);   // the next update or the uninstaller takes it away
end;
