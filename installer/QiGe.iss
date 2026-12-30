#ifdef DisplayHash
#define Payload "..\.build\virtual-installed\栖格桌面"
#else
#define Payload "..\.build\compact\栖格桌面"
#endif
#define ExeName "栖格桌面.exe"
#ifdef InstallCheck
  #define AppKey "QiGeDesktop.InstallerTest"
  #define Title "栖格桌面 安装验证"
  #define LegacyRestoreLink "{app}\测试开始菜单\栖格桌面还原 安装验证.lnk"
  ; The installer test uses an inert text fixture, never an installed program.
  #define LegacyHelperHash "8015A2312BA0C3D908B0E67691DF9F2924FB966D2145CE9A869DC983605AC8A1"
  #define SessionKey "QiGe.Desktop.InstallerTest"
  #define DesktopDir "{app}\测试桌面"
  #define DataDir "{app}\测试用户\.QiGeDesktop"
  #define LegacyDir "{app}\测试用户\Local\QiGeDesktop"
#else
  #define AppKey "QiGeDesktop"
  #define Title "栖格桌面"
  #define LegacyRestoreLink "{userprograms}\栖格桌面还原.lnk"
  #define LegacyHelperHash "5BF4CABF4F75CEFFD85A7C2F56A0E2CF8BC30AEBDBC65E743D91DD8B6BF9BE6D"
  #define SessionKey "QiGe.Desktop"
  #define DesktopDir "{userdesktop}"
  #define DataDir "{%USERPROFILE}\.QiGeDesktop"
  #define LegacyDir "{localappdata}\QiGeDesktop"
#endif
#define Marker DataDir + "\restore-icons.pending"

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
ConfirmUninstall=确定要卸载 %1 吗？%n%n将按上一步的选择处理本机布局和设置，桌面原文件会保留。

[InstallDelete]
Type: files; Name: "{app}\壁纸交互测试.exe"
Type: files; Name: "{app}\壁纸交互测试.exe.config"

[Files]
; Do not rewrite an unchanged component while it is mapped in the shell.
Source: "{#Payload}\ExplorerTAP.dll"; DestDir: "{app}"; Hash: "{#TapHash}"; Flags: ignoreversion; Check: NeedsComponent('ExplorerTAP.dll', '{#TapHash}')
Source: "{#Payload}\QiGeAppearance.dll"; DestDir: "{app}"; Hash: "{#AppearanceHash}"; Flags: ignoreversion; Check: NeedsComponent('QiGeAppearance.dll', '{#AppearanceHash}')
Source: "{#Payload}\QiGeTrayPosition.dll"; DestDir: "{app}"; Hash: "{#LayoutHash}"; Flags: ignoreversion; Check: NeedsComponent('QiGeTrayPosition.dll', '{#LayoutHash}')
#ifdef DisplayHash
Source: "{#Payload}\QiGeIconView17.dll"; DestDir: "{app}"; Hash: "{#DisplayHash}"; Flags: ignoreversion; Check: NeedsComponent('QiGeIconView17.dll', '{#DisplayHash}')
#endif
Source: "{#Payload}\{#ExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\{#ExeName}.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\*.dll"; Excludes: "ExplorerTAP.dll,QiGeAppearance.dll,QiGeTrayPosition.dll,QiGeIconView17.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\ThirdPartyNotices.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\TranslucentTB-LICENSE.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\TranslucentTB-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\TTB-052.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\使用说明.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#Title}"; Filename: "{app}\{#ExeName}"; Parameters: "--settings"; WorkingDir: "{app}"; Comment: "QiGe Desktop 桌面整理与设置中心"
Name: "{#DesktopDir}\{#Title}"; Filename: "{app}\{#ExeName}"; WorkingDir: "{app}"; Check: WantsDesktopLink

#ifdef DisplayHash
; Static per-user Shell verbs also work after the organizer has fully exited.
; Keep installer fixtures outside of the live DesktopBackground branch.
#ifdef InstallCheck
  #define MenuKey "Software\QiGeDesktop.InstallerMenuTest"
#else
  #define MenuKey "Software\Classes\DesktopBackground\shell\QiGe.Desktop"
#endif
[Registry]
Root: HKCU; Subkey: "{#MenuKey}"; ValueType: string; ValueName: "MUIVerb"; ValueData: "栖格桌面 · 开启或退出整理"; Flags: uninsdeletekey
Root: HKCU; Subkey: "{#MenuKey}"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\{#ExeName}"",0"
Root: HKCU; Subkey: "{#MenuKey}\command"; ValueType: string; ValueData: """{app}\{#ExeName}"" --toggle-organize"
Root: HKCU; Subkey: "{#MenuKey}.Wallpaper"; ValueType: string; ValueName: "MUIVerb"; ValueData: "栖格桌面 · 纯净壁纸模式"; Flags: uninsdeletekey
Root: HKCU; Subkey: "{#MenuKey}.Wallpaper"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\{#ExeName}"",0"
Root: HKCU; Subkey: "{#MenuKey}.Wallpaper\command"; ValueType: string; ValueData: """{app}\{#ExeName}"" --clean"
#endif

[Run]
Filename: "{app}\{#ExeName}"; Parameters: "--startup"; Description: "启动{#Title}，显示桌面格子"; Flags: nowait postinstall skipifsilent

[Code]
const
#ifdef InstallCheck
  RunKey = 'Software\QiGeDesktop.InstallerTest';
#else
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
#endif
  RunName = '{#SessionKey}';
#ifdef DisplayHash
  RestoreGate = 'Local\{#SessionKey}.Uninstalling';
#endif
  Instance = 'Local\{#SessionKey}.V1';
  GuardAlive = 'Local\{#SessionKey}.GuardAlive';
  QuitEvent = 'Local\{#SessionKey}.Quit';
  PreviewQuitEvent = 'Local\{#SessionKey}.Preview050.Quit';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#AppKey}_is1';
var
  DesktopBox: TNewCheckBox;
  PreviousPath, PreviousVersion: String;
  PurgeData: Boolean;
#ifdef DisplayHash
  GateHandle: THandle;
  RestoreComplete: Boolean;
#endif

function OpenEvent(Access: Cardinal; Inherit: Boolean; Name: String): THandle;
  external 'OpenEventW@kernel32.dll stdcall';
function SignalEvent(Event: THandle): Boolean;
  external 'SetEvent@kernel32.dll stdcall';
function CloseEvent(Event: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';
function OpenForWrite(Path: String; Access, Share: Cardinal; Security: THandle;
  Disposition, Flags: Cardinal; Template: THandle): THandle;
  external 'CreateFileW@kernel32.dll stdcall setuponly';

function NeedsComponent(Name, Expected: String): Boolean;
var Path: String;
begin
  Path := AddBackslash(WizardDirValue) + Name;
  Result := True;
  if FileExists(Path) then try
    Result := CompareText(GetSHA256OfFile(Path), Expected) <> 0;
  except
    Log('无法校验现有组件 ' + Name);
  end;
end;

// OPEN_EXISTING only. No truncation, delayed reboot writes or Explorer restart.
function CheckComponent(Name, Expected: String): String;
var Path: String; Handle: THandle;
begin
  Result := '';
  Path := AddBackslash(WizardDirValue) + Name;
  if not FileExists(Path) or not NeedsComponent(Name, Expected) then Exit;
  Handle := OpenForWrite(Path, $40000000, 7, 0, 3, 0, 0);
  if Handle = THandle(-1) then
    Result := '无法更新 ' + Name + '。请检查目录写入权限。若组件仍被资源管理器使用，请保存工作，注销并重新登录后再安装。'
  else
    CloseEvent(Handle);
end;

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
  RegQueryStringValue(HKCU, UninstallKey, 'DisplayVersion', PreviousVersion);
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
      Result := '检测到带独立运行库的旧版本。请先在 Windows 的“已安装的应用”中卸载旧版，再安装精简版。默认保留布局和分组。'
    else if CompareText(Path, PreviousPath) <> 0 then
      Result := '已安装在 ' + PreviousPath + '。如需更换位置，请先卸载旧版本，默认保留布局和分组。';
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

function QiGeStopped: Boolean;
begin
  Result := not CheckForMutexes(Instance) and not CheckForMutexes(GuardAlive);
end;

// An interrupted main process can leave the helper finishing a restore.
// Never replace either executable or purge its data until both are done.
function StopQiGe: Boolean;
var Handle: THandle; I: Integer;
begin
  Result := QiGeStopped;
  if Result then Exit;
  if CheckForMutexes(Instance) then begin
    Handle := OpenEvent(2, False, QuitEvent);
    if Handle = 0 then Handle := OpenEvent(2, False, PreviewQuitEvent);
    if Handle <> 0 then try
      SignalEvent(Handle);
    finally
      CloseEvent(Handle);
    end;
  end;
  // Allow for the helper's legacy desktop recovery retries (up to 15 seconds).
  for I := 1 to 200 do begin
    Sleep(100);
#ifdef InstallCheck
    // Let the isolated test release its fake helper only after we wait for it.
    if not CheckForMutexes(Instance) and CheckForMutexes(GuardAlive) then begin
      Handle := OpenEvent(2, False, GuardAlive + '.Waiting');
      if Handle <> 0 then try
        SignalEvent(Handle);
      finally
        CloseEvent(Handle);
      end;
    end;
#endif
    if QiGeStopped and not FileExists(ExpandConstant('{#Marker}')) then begin
      Sleep(300);
      Result := QiGeStopped;
      Exit;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := ValidateLocation;
  if (Result = '') and not StopQiGe then
    Result := '栖格桌面还未完成退出。请等待桌面还原完成后再重试。';
  if Result = '' then Result := CheckComponent('ExplorerTAP.dll', '{#TapHash}');
  if Result = '' then Result := CheckComponent('QiGeAppearance.dll', '{#AppearanceHash}');
  if Result = '' then Result := CheckComponent('QiGeTrayPosition.dll', '{#LayoutHash}');
#ifdef DisplayHash
  if Result = '' then Result := CheckComponent('QiGeIconView17.dll', '{#DisplayHash}');
#endif
end;

function StartupCommand: String;
begin
  Result := ExpandConstant('"{app}\{#ExeName}" --startup');
end;

function RegularUpgradeFile(Path: String): Boolean;
var Rec: TFindRec;
begin
  Result := False;
  if FindFirst(Path, Rec) then try
    // Leave directories and reparse points alone.
    Result := (Rec.Attributes and ($10 or $400)) = 0;
  finally
    FindClose(Rec);
  end;
end;

// Retire only the two artifacts owned by the previous 0.5.14 installation.
procedure RetireLegacyRestore;
var Helper, Link: String; Shell, Shortcut: Variant;
begin
  if (PreviousVersion <> '0.5.14') or
     (CompareText(PreviousPath, ExpandConstant('{app}')) <> 0) then Exit;
  Helper := ExpandConstant('{app}\栖格还原助手.exe');
  if RegularUpgradeFile(Helper) then try
    if CompareText(GetSHA256OfFile(Helper), '{#LegacyHelperHash}') = 0 then begin
      if not DeleteFile(Helper) then Log('未能移除旧版还原助手。');
    end else Log('保留与旧版还原助手校验值不符的文件。');
  except
    Log('保留无法校验的同名程序。');
  end;
  Link := ExpandConstant('{#LegacyRestoreLink}');
  if RegularUpgradeFile(Link) then try
    Shell := CreateOleObject('WScript.Shell');
    Shortcut := Shell.CreateShortcut(Link);
    if (CompareText(Shortcut.TargetPath, ExpandConstant('{app}\{#ExeName}')) = 0) and
       (Shortcut.Arguments = '--restore') then begin
      if not DeleteFile(Link) then Log('未能移除旧版还原入口。');
    end else Log('保留目标或参数不匹配的同名快捷方式。');
  except
    Log('保留无法识别的同名快捷方式。');
  end;
end;

procedure CurStepChanged(Step: TSetupStep);
var
  Current, Suffix, Link: String;
  Shell: Variant;
begin
  if Step <> ssPostInstall then Exit;
  RetireLegacyRestore;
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

#include "UninstallData.iss"

#ifdef DisplayHash
function HoldRestoreGate(Attributes: THandle; Owner: Boolean; Name: String): THandle;
  external 'CreateMutexW@kernel32.dll stdcall uninstallonly';

function RestoreBeforeRemoval: Boolean;
var ProgramPath, Args, Problem: String; Code: Integer;
begin
  Result := False;
  ProgramPath := ExpandConstant('{app}\{#ExeName}');
#ifdef InstallCheck
  Args := '--uninstall-check';
#else
  Args := '--uninstall-restore';
#endif
  Problem := '无法验证或运行恢复程序，请在原位置覆盖安装后重试。';
  Code := -1;
  try
    if RegularUpgradeFile(ProgramPath) and
       (CompareText(GetSHA256OfFile(ProgramPath), '{#AppHash}') = 0) and
       Exec(ProgramPath, Args, ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Code) then begin
      Result := (Code = 0) and QiGeStopped and not FileExists(ExpandConstant('{#Marker}'));
      case Code of
        2: Problem := '旧版收纳的原件未能全部归还。请检查文件占用、桌面权限和布局文件，再重试卸载。' + #13#10 +
          ExpandConstant('{%USERPROFILE}\栖格收纳');
        4: Problem := 'Windows 正在恢复桌面图标。请稍后重试。';
        5: Problem := '任务栏状态尚未恢复。请先正常退出栖格，必要时重新登录 Windows 后再试。';
      else
        Problem := '栖格实例仍在运行或桌面尚未恢复。请稍后重试。';
      end;
    end;
  except
    Log('检查归还状态时发生错误。');
  end;
  Log(Format('栖格桌面卸载前归还结果 %d', [Code]));
  if not Result then
    SuppressibleMsgBox('已停止卸载，保留程序与配置。' + #13#10 + Problem, mbError, MB_OK, IDOK);
end;

procedure DeinitializeUninstall;
begin
  if GateHandle <> 0 then CloseEvent(GateHandle);
end;
#endif

procedure CurUninstallStepChanged(Step: TUninstallStep);
var Current: String;
begin
  if (Step = usPostUninstall) and QiGeStopped then begin
#ifdef DisplayHash
    if not RestoreComplete then Exit;
#endif
    RemoveTaskbarCache;
    if PurgeData then PurgeAfterUninstall;
  end;
  if Step <> usUninstall then Exit;
#ifdef DisplayHash
  // Keep ordinary launches out until the uninstaller has finished with the profile.
  if CheckForMutexes(RestoreGate) then Abort;
  GateHandle := HoldRestoreGate(0, False, RestoreGate);
  if GateHandle = 0 then Abort;
#endif
  if not StopQiGe or FileExists(ExpandConstant('{#Marker}')) then begin
    SuppressibleMsgBox('栖格尚未退出或系统图标尚未恢复。请打开栖格并正常退出后，再重试卸载。', mbError, MB_OK, IDOK);
    Abort;
  end;
#ifdef DisplayHash
  RestoreComplete := RestoreBeforeRemoval;
  if not RestoreComplete then Abort;
#endif
  if RegQueryStringValue(HKCU, RunKey, RunName, Current) and
     (CompareText(Current, StartupCommand) = 0) then
    RegDeleteValue(HKCU, RunKey, RunName);
end;
