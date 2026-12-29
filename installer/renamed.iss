// Before 0.1.8.1 the program was called {#OldExe}. Setup over such a version takes the old file away and leads to the new one
// what Windows starts: the autostart entry and the shortcuts. An entry that is not there is not made.
// The old versions need nothing for this: they start Setup, close and look at nothing afterwards.

[Code]
// The program in the folder of the installation, under either name.
function IsHere(FileName: String): Boolean;
begin
  Result := (CompareText(FileName, ExpandConstant('{app}\{#Exe}')) = 0) or (CompareText(FileName, ExpandConstant('{app}\{#OldExe}')) = 0);
end;

// Shortcuts that people have made themselves, or pinned to the taskbar.
procedure Relink(Folder: String);
var
  Find: TFindRec;
  Shell, Link: Variant;
begin
  if not FindFirst(AddBackslash(Folder) + '*.lnk', Find) then exit;
  try
    Shell := CreateOleObject('WScript.Shell');
    repeat
      try
        Link := Shell.CreateShortcut(AddBackslash(Folder) + Find.Name);
        if CompareText(Link.TargetPath, ExpandConstant('{app}\{#OldExe}')) = 0 then
        begin
          Link.TargetPath := ExpandConstant('{app}\{#Exe}');
          if Pos(Lowercase('{#OldExe}'), Lowercase(Link.IconLocation)) > 0 then Link.IconLocation := ExpandConstant('{app}\{#Exe}') + ',0';
          Link.Save;
          Log('Shortcut led to the new name: ' + Find.Name);
        end;
      except
        Log('Shortcut left as it is: ' + Find.Name);
      end;
    until not FindNext(Find);
  finally
    FindClose(Find);
  end;
end;

<event('CurStepChanged')>
procedure RenamedCurStepChanged(Step: TSetupStep);
var
  Old, Entry: String;
begin
  if Step <> ssPostInstall then exit;
  Old := ExpandConstant('{app}\{#OldExe}');
  if RegQueryStringValue(HKEY_CURRENT_USER, RunKey, '{#RunValue}', Entry) and (CompareText(RemoveQuotes(Entry), Old) = 0) then
    RegWriteStringValue(HKEY_CURRENT_USER, RunKey, '{#RunValue}', '"' + ExpandConstant('{app}\{#Exe}') + '"');
#ifndef TRY
  if KeptOld then
  begin
    Relink(ExpandConstant('{userdesktop}'));
    Relink(ExpandConstant('{userprograms}'));
    Relink(ExpandConstant('{userappdata}\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar'));
  end;
#endif
  ThrowKept;
end;
