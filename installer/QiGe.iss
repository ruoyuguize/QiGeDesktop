#define Payload "..\.build\compact\栖格桌面"
#define ExeName "栖格桌面.exe"
#ifdef InstallCheck
  #define AppKey "QiGeDesktop.InstallerTest"
  #define Title "栖格桌面 安装验证"
  #define SessionKey "QiGe.Desktop.InstallerTest"
  #define DesktopDir "{app}\测试桌面"
  #define Marker "{tmp}\QiGe-InstallerTest.pending"
#else
  #define AppKey "QiGeDesktop"
  #define Title "栖格桌面"
  #define SessionKey "QiGe.Desktop"
  #define DesktopDir "{userdesktop}"
  #define Marker "{%USERPROFILE}\.QiGeDesktop\restore-icons.pending"
#endif

[Setup]
AppId={#AppKey}
AppName={#Title}
AppVersion={#AppVersion}
AppPublisher=QiGe Desktop
VersionInfoVersion={#AppVersion}.0
VersionInfoDescription={#Title} 安装程序
DefaultDirName={localappdata}\Programs\{#AppKey}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
DisableWelcomePage=yes
DisableDirPage=no
DisableProgramGroupPage=yes
DisableReadyPage=yes
DirExistsWarning=no
AllowNoIcons=no
AllowUNCPath=no
CloseApplications=no
RestartApplications=no
SetupMutex=Local\{#AppKey}.Setup
WizardStyle=modern dynamic
WizardSmallImageFile=..\.build\wizard-icon.png
WizardImageFile=
SetupIconFile=..\src\qige.ico
UninstallDisplayIcon={app}\{#ExeName}
UninstallDisplayName={#Title}
Compression=lzma2/normal
SolidCompression=yes

[Languages]
Name: "zh"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Messages]
WizardSelectDir=安装{#Title}
SelectDirDesc=选择安装位置和快捷方式
SelectDirLabel3=仅为当前用户安装。安装后，在开始菜单搜索“{#Title}”即可打开设置中心。
SelectDirBrowseLabel=请选择一个空文件夹，或使用下方的默认位置。
FinishedLabel=在开始菜单搜索“{#Title}”即可启动并打开设置中心。也可以右键格子进入设置或退出程序。
ConfirmUninstall=是否卸载 %1？%n%n已保存的格子布局、分组和原文件都会保留。

[Files]
Source: "{#Payload}\{#ExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\{#ExeName}.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\壁纸交互测试.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\壁纸交互测试.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\*.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\ThirdPartyNotices.txt"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "{#Payload}\使用说明.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\wallpaper\index.html"; DestDir: "{app}\wallpaper"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#Title}"; Filename: "{app}\{#ExeName}"; Parameters: "--settings"; WorkingDir: "{app}"; Comment: "QiGe Desktop 桌面整理与设置中心"
Name: "{#DesktopDir}\{#Title}"; Filename: "{app}\{#ExeName}"; WorkingDir: "{app}"; Check: WantsDesktopLink

[Run]
Filename: "{app}\{#ExeName}"; Parameters: "--startup"; Description: "启动{#Title}，显示桌面格子"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  RunName = '{#SessionKey}';
  Instance = 'Local\{#SessionKey}.V1';
  QuitEvent = 'Local\{#SessionKey}.Quit';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#AppKey}_is1';
var
  DesktopBox: TNewCheckBox;
  PreviousPath: String;

function OpenEvent(Access: Cardinal; Inherit: Boolean; Name: String): THandle;
  external 'OpenEventW@kernel32.dll stdcall';
function SignalEvent(Event: THandle): Boolean;
  external 'SetEvent@kernel32.dll stdcall';
function CloseEvent(Event: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';

function InitializeSetup: Boolean;
begin
  Result := IsDotNetInstalled(net48, 0);
  if not Result then
    SuppressibleMsgBox('栖格桌面需要 .NET Framework 4.8 或更高版本。请先安装此 Windows 组件，再重新运行安装程序。',
      mbCriticalError, MB_OK, IDOK);
end;

function WantsDesktopLink: Boolean;
begin
  Result := DesktopBox.Checked;
end;

procedure InitializeWizard;
var
  Hint: TNewStaticText;
begin
  RegQueryStringValue(HKCU, UninstallKey, 'InstallLocation', PreviousPath);
  PreviousPath := RemoveBackslashUnlessRoot(PreviousPath);
  DesktopBox := TNewCheckBox.Create(WizardForm);
  with DesktopBox do begin
    Parent := WizardForm.DirEdit.Parent;
    Left := WizardForm.DirEdit.Left;
    Top := WizardForm.DirEdit.Top + WizardForm.DirEdit.Height + ScaleY(18);
    Width := WizardForm.DirEdit.Width;
    Height := ScaleY(20);
    Caption := '创建桌面快捷方式(&D)';
    Checked := ExpandConstant('{param:DESKTOPICON|' + GetPreviousData('DesktopIcon','1') + '}') = '1';
  end;
  Hint := TNewStaticText.Create(WizardForm);
  with Hint do begin
    Parent := DesktopBox.Parent;
    Left := DesktopBox.Left;
    Top := DesktopBox.Top + DesktopBox.Height + ScaleY(12);
    AutoSize := False;
    Width := Parent.ClientWidth - Left;
    Height := ScaleY(38);
    WordWrap := True;
    Caption := '安装时会正常退出正在运行的栖格桌面。已有的格子、分组和设置都会保留。';
  end;
end;

procedure RegisterPreviousData(PreviousDataKey: Integer);
begin
  if WantsDesktopLink then SetPreviousData(PreviousDataKey, 'DesktopIcon', '1')
  else SetPreviousData(PreviousDataKey, 'DesktopIcon', '0');
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpSelectDir then
    Log(Format('Destination page: directory editor bottom=%d, desktop option=%d..%d, panel height=%d', [
       WizardForm.DirEdit.Top + WizardForm.DirEdit.Height, DesktopBox.Top,
       DesktopBox.Top + DesktopBox.Height, DesktopBox.Parent.ClientHeight]));
end;

function NonEmptyFolder(Path: String): Boolean;
var R: TFindRec;
begin
  Result := False;
  if FindFirst(AddBackslash(Path) + '*', R) then try
    repeat
      if (R.Name <> '.') and (R.Name <> '..') then begin
        Result := True;
        Break;
      end;
    until not FindNext(R);
  finally
    FindClose(R);
  end;
end;

function ValidateLocation: String;
var Path: String;
begin
  Result := '';
  Path := RemoveBackslashUnlessRoot(ExpandFileName(WizardDirValue));
  if PreviousPath <> '' then begin
    if DirExists(AddBackslash(PreviousPath) + 'runtime\shared\Microsoft.WindowsDesktop.App') then
      Result := '检测到带独立运行库的旧版本。请先在 Windows 的“已安装的应用”中卸载旧版，再安装精简版。布局和分组会保留。'
    else if CompareText(Path, PreviousPath) <> 0 then
      Result := '已安装在 ' + PreviousPath + '。如需更换位置，请先卸载旧版本，布局和分组会保留。';
  end else if NonEmptyFolder(Path) then
    Result := '所选文件夹内已有文件。请为栖格选择一个空文件夹，避免覆盖已有文件。';
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var Problem: String;
begin
  Result := True;
  if CurPageID <> wpSelectDir then Exit;
  Problem := ValidateLocation;
  Result := Problem = '';
  if not Result then SuppressibleMsgBox(Problem, mbError, MB_OK, IDOK);
end;

// Use the same request as the desktop context menu. Never kill the app or its icon guard.
function StopQiGe: Boolean;
var Handle: THandle; I: Integer;
begin
  Result := not CheckForMutexes(Instance);
  if Result then Exit;
  Handle := OpenEvent(2, False, QuitEvent);
  if Handle = 0 then Exit;
  try
    if not SignalEvent(Handle) then Exit;
  finally
    CloseEvent(Handle);
  end;
  for I := 1 to 100 do begin
    Sleep(100);
    if not CheckForMutexes(Instance) and
       not FileExists(ExpandConstant('{#Marker}')) then begin
      Sleep(300);
      Result := True;
      Exit;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := ValidateLocation;
  if (Result = '') and not StopQiGe then
    Result := '栖格桌面还未完成退出。请检查是否有提示，正常退出栖格后再重试。';
end;

function StartupCommand: String;
begin
  Result := ExpandConstant('"{app}\{#ExeName}" --startup');
end;

procedure CurStepChanged(Step: TSetupStep);
var
  Current, Suffix, Link: String;
  Shell: Variant;
begin
  if Step <> ssPostInstall then Exit;
  // Only migrate an existing QiGe startup entry. A clean install keeps it off.
  Suffix := '\{#ExeName}" --startup';
  if RegQueryStringValue(HKCU, RunKey, RunName, Current) and
     (Copy(Current, 1, 1) = '"') and
     (CompareText(Copy(Current, Length(Current)-Length(Suffix)+1, Length(Suffix)), Suffix) = 0) then
    RegWriteStringValue(HKCU, RunKey, RunName, StartupCommand);
  if not WantsDesktopLink then begin
    Link := ExpandConstant('{#DesktopDir}\{#Title}.lnk');
    if FileExists(Link) then try
      Shell := CreateOleObject('WScript.Shell');
      if CompareText(Shell.CreateShortcut(Link).TargetPath, ExpandConstant('{app}\{#ExeName}')) = 0 then
        DeleteFile(Link);
    except
      Log('保留无法识别的桌面快捷方式。');
    end;
  end;
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var Current: String;
begin
  if Step <> usUninstall then Exit;
  if not StopQiGe then begin
    SuppressibleMsgBox('栖格尚未正常退出。请先从右键菜单退出栖格，再重试卸载。', mbError, MB_OK, IDOK);
    Abort;
  end;
  if RegQueryStringValue(HKCU, RunKey, RunName, Current) and
     (CompareText(Current, StartupCommand) = 0) then
    RegDeleteValue(HKCU, RunKey, RunName);
end;
