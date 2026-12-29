// The interactive choice precedes Inno's final confirmation. No files change here.
function InitializeUninstall: Boolean;
var
  Dialog: TSetupForm;
  Choice: TNewCheckBox;
  Heading, Details: TNewStaticText;
  Next, CancelButton: TNewButton;
begin
  Result := True;
  if UninstallSilent then begin
    PurgeData := ExpandConstant('{param:PURGEDATA|0}') = '1';
    Exit;
  end;
  Dialog := CreateCustomForm(420, 189, True, True);
  try
    Dialog.Caption := '卸载{#Title}';
    Heading := TNewStaticText.Create(Dialog);
    with Heading do begin
      Parent := Dialog;
      Left := ScaleX(20);
      Top := ScaleY(18);
      Font.Style := [fsBold];
      Caption := '卸载后，是否保留你的桌面布局？';
    end;
    Choice := TNewCheckBox.Create(Dialog);
    with Choice do begin
      Parent := Dialog;
      SetBounds(ScaleX(20), ScaleY(46), ScaleX(380), ScaleY(22));
      Caption := '同时删除本机布局和设置(&D)';
      Checked := False;
    end;
    Details := TNewStaticText.Create(Dialog);
    with Details do begin
      Parent := Dialog;
      AutoSize := False;
      WordWrap := True;
      SetBounds(ScaleX(20), ScaleY(76), ScaleX(380), ScaleY(62));
      Caption := '默认保留，重装后可以继续使用原布局。' + #13#10 +
        '勾选后将永久删除当前用户的格子分组、设置、自动备份和日志。' + #13#10 +
        '桌面原文件、映射文件夹和另行导出的布局都会保留。';
    end;
    Next := TNewButton.Create(Dialog);
    with Next do begin
      Parent := Dialog;
      SetBounds(ScaleX(218), ScaleY(146), ScaleX(86), ScaleY(26));
      Caption := '下一步(&N)';
      Default := True;
      ModalResult := mrOk;
    end;
    CancelButton := TNewButton.Create(Dialog);
    with CancelButton do begin
      Parent := Dialog;
      SetBounds(ScaleX(314), ScaleY(146), ScaleX(86), ScaleY(26));
      Caption := '取消';
      Cancel := True;
      ModalResult := mrCancel;
    end;
    Dialog.FlipAndCenterIfNeeded(True, nil, False);
    Result := Dialog.ShowModal = mrOk;
    PurgeData := Result and Choice.Checked;
  finally
    Dialog.Free;
  end;
end;

function FileAttributes(Path: String): Integer;
  external 'GetFileAttributesW@kernel32.dll stdcall uninstallonly';

function IsDigits(Value: String; Hex: Boolean): Boolean;
var I: Integer; Allowed: String;
begin
  Allowed := '0123456789';
  if Hex then Allowed := Allowed + 'abcdef';
  Result := False;
  for I := 1 to Length(Value) do
    if Pos(Value[I], Allowed) = 0 then Exit;
  Result := True;
end;

// Mirror Store.Save and Store.Load. Never expand a wildcard in a delete operation.
function IsStoredFile(Name: String): Boolean;
var S: String;
begin
  S := Lowercase(Name);
  Result := (S = 'layout.json') or (S = 'layout.json.bak') or (S = 'taskbar.json') or (S = 'audio.json') or
    (S = 'before-sort.json') or (S = 'before-sort.json.bak') or (S = 'desktop-return.json') or (S = 'error.log') or
    (S = 'taskbar-engine.txt') or (S = 'desktop-owner.txt');
  if Result then Exit;
  if (Pos('layout.json.damaged-', S) = 1) or (Pos('desktop-return.json.damaged-', S) = 1) then begin
    Delete(S, 1, Pos('.damaged-', S) + Length('.damaged-') - 1);
    if Length(S) = 18 then
      Result := (S[9] = '-') and IsDigits(Copy(S, 1, 8) + Copy(S, 10, 9), False);
    Exit;
  end;
  if Pos('layout.json.', S) = 1 then Delete(S, 1, Length('layout.json.'))
  else if Pos('desktop-return.json.', S) = 1 then Delete(S, 1, Length('desktop-return.json.'))
  else if Pos('desktop-owner.txt.', S) = 1 then Delete(S, 1, Length('desktop-owner.txt.'))
  else if Pos('audio.json.', S) = 1 then Delete(S, 1, Length('audio.json.'))
  else if Pos('taskbar.json.', S) = 1 then Delete(S, 1, Length('taskbar.json.'))
  else if Pos('taskbar-engine.txt.', S) = 1 then Delete(S, 1, Length('taskbar-engine.txt.'))
  else if Pos('before-sort.json.', S) = 1 then Delete(S, 1, Length('before-sort.json.'))
  else Exit;
  Result := (Length(S) = 36) and (Copy(S, 33, 4) = '.tmp') and IsDigits(Copy(S, 1, 32), True);
end;

const
  DirectoryAttr = $10;
  ReparseAttr = $400;

function ClearStoredData(Dir: String): Boolean;
var R: TFindRec; Attr, Err: Integer;
begin
  Attr := FileAttributes(Dir);
  if Attr = -1 then begin
    Err := DLLGetLastError;
    Result := (Err = 2) or (Err = 3);
    Exit;
  end;
  Result := (Attr and (DirectoryAttr or ReparseAttr)) = DirectoryAttr;
  if not Result then Exit;
  if FindFirst(Dir + '\*', R) then try
    repeat
      if IsStoredFile(R.Name) then begin
        if (R.Attributes and (DirectoryAttr or ReparseAttr)) <> 0 then Result := False
        else if not DeleteFile(Dir + '\' + R.Name) then Result := False;
      end;
    until not FindNext(R);
  finally
    FindClose(R);
  end else Result := False;
  // Only remove empty directories. Other files and all subdirectories stay put.
  if Result and not NonEmptyFolder(Dir) then Result := RemoveDir(Dir);
end;

// Only the pinned, private portable download belongs to this app. Never
// recurse into a user folder or modify an independently installed copy.
function PlainFolder(Path: String): Boolean;
begin
  Result := (FileAttributes(Path) and (DirectoryAttr or ReparseAttr)) = DirectoryAttr;
end;

procedure RemoveComponentFile(Dir, Name: String);
var Path: String; Attr: Integer;
begin
  Path := Dir + '\' + Name;
  Attr := FileAttributes(Path);
  if (Attr <> -1) and ((Attr and (DirectoryAttr or ReparseAttr)) = 0) then
    if not DeleteFile(Path) then Log('未移除组件文件 ' + Name);
end;

procedure RemoveTaskbarCache;
var Data, Parent, Dir, Assets: String;
begin
  Data := ExpandConstant('{#DataDir}');
  Parent := Data + '\Taskbar';
  Dir := Parent + '\2026.4-x64';
  Assets := Dir + '\Assets';
  if not PlainFolder(Data) or not PlainFolder(Parent) or not PlainFolder(Dir) then Exit;
  if FileExists(Data + '\taskbar-running.txt') then Exit;
  RemoveComponentFile(Dir, 'TranslucentTB.exe');
  RemoveComponentFile(Dir, 'ExplorerHooks.dll');
  RemoveComponentFile(Dir, 'ExplorerTAP.dll');
  RemoveComponentFile(Dir, 'ProgramLog.dll');
  RemoveComponentFile(Dir, 'Xaml.dll');
  RemoveComponentFile(Dir, 'resources.pri');
  RemoveComponentFile(Dir, 'settings.json');
  if PlainFolder(Assets) then begin
    RemoveComponentFile(Assets, 'SplashScreen.jpeg');
    RemoveComponentFile(Assets, 'SplashScreen.scale-400.jpeg');
    if not NonEmptyFolder(Assets) then RemoveDir(Assets);
  end;
  if not NonEmptyFolder(Dir) then RemoveDir(Dir);
  if not NonEmptyFolder(Parent) then RemoveDir(Parent);
end;

procedure PurgeAfterUninstall;
var Success: Boolean;
begin
  Success := not CheckForMutexes(Instance) and not FileExists(ExpandConstant('{#Marker}')) and
    not FileExists(ExpandConstant('{app}\{#ExeName}'));
  if Success then begin
    // Remove old migration sources first so they cannot resurrect a deleted layout.
    Success := ClearStoredData(ExpandConstant('{#LegacyDir}'));
    if Success then Success := ClearStoredData(ExpandConstant('{#DataDir}'));
  end;
  if Success then Log('已清除栖格桌面的本机布局和设置。')
  else begin
    Log('本机数据未完全清除。');
    SuppressibleMsgBox('部分栖格数据未能清除。请检查文件是否被占用，以及数据目录是否为链接。' +
      (#13#10) + ExpandConstant('{#DataDir}') + #13#10 + ExpandConstant('{#LegacyDir}'),
      mbError, MB_OK, IDOK);
  end;
end;
