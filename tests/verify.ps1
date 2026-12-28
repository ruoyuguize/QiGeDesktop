# Inspect the actual installation in the logged-in Windows session. No synthetic input.
param([string]$AppDir,[string]$Output)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(!$AppDir){
    $AppDir=(Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\QiGeDesktop_is1' -ErrorAction SilentlyContinue).InstallLocation
    if(!$AppDir){$AppDir=Join-Path $root '.build\compact\栖格桌面'}
}
if(!$Output){$Output=Join-Path $root '.build\qa'}
$Output=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
[void][IO.Directory]::CreateDirectory($Output)
$exe=(Resolve-Path -LiteralPath (Join-Path $AppDir '栖格桌面.exe')).Path
if(!(Get-Process -Name '栖格桌面' -ErrorAction SilentlyContinue | Where-Object Path -eq $exe)){
    throw '请先启动待测目录的栖格桌面，显示格子并保持桌面解锁。'
}
$log=Join-Path $Output ('desktop-'+[guid]::NewGuid().ToString('N')+'.txt')
$p=Start-Process -WindowStyle Hidden -FilePath $exe -ArgumentList @('--probe-readonly','--icons',('"'+$log+'"')) -PassThru
if(!$p.WaitForExit(60000)){throw '读取系统图标超时，请检查资源管理器。'}
if($p.ExitCode){throw "只读诊断失败 $($p.ExitCode)"}
$data=Get-Content -LiteralPath $log -Raw
$data -split '\r?\n' | Where-Object {$_ -notmatch '^(Coordinates|Positions)'}
"日志 $log"
if($data -notmatch '(?m)^DesktopHost = True\r?$' -or $data -notmatch '(?m)^Menu = False\r?$'){throw '请检查桌面宿主及旧菜单'}
if($data -notmatch '(?m)^Shell = (\d+) Missing = 0\r?$'){throw '桌面项目缺失或未读取到 Shell 统计'}
$shellCount=[int]$Matches[1]
if($data -notmatch '(?m)^Tiles = (\d+) Visible = \1 OnScreen = \1\r?$'){throw '格子未全部显示在屏幕内'}
$tiles=[int]$Matches[1]
if((Get-Item -LiteralPath $exe).VersionInfo.FileVersionRaw.ToString() -in '0.5.1.0','0.5.2.0','0.5.3.0','0.5.4.0','0.5.5.0','0.5.6.0','0.5.7.0','0.5.8.0','0.5.9.0','0.5.10.0','0.5.11.0','0.5.12.0' -and
    $data -notmatch '(?m)^NativeViews = 0 Contained = 0 Items = 0\r?$'){throw '检测到原生内容窗口，需检查格内交互回退'}
if($data -notmatch "(?m)^ToolTiles = $tiles/$tiles\r?$"){throw '格子窗口未全部从 Alt+Tab 排除'}
if($data -notmatch '(?m)^NativeDesktop = True DesktopReferences = (\d+) LooseVisible = 0\r?$'){throw '未使用原生桌面或仍有独立图标窗口'}
# Shared desktop references can remain in tiles. Their count depends on the current layout.
if([int]$Matches[1] -gt $shellCount){throw '格子引用数超过原生桌面项目数'}
if($data -notmatch '(?m)^FWF_NOICONS = False\r?$'){throw '本项检查需要开启 Windows 的“显示桌面图标”'}
if($data -notmatch '(?m)^NativeListVisible = True\r?$' -or $data -notmatch '(?m)^NativeListClipped = False\r?$'){throw '原生桌面图标列表未显示或仍被裁剪'}
if(Test-Path -LiteralPath (Join-Path $HOME '.QiGeDesktop\restore-icons.pending')){throw '仍有旧版本的桌面图标恢复记录'}
$groups=[regex]::Matches($data,'Icons = (\d+)/(\d+) SampleMenu = (-?\d+)')
if(!$groups.Count -and !$shellCount){Write-Warning '没有可抽样的图标，未验证图标和菜单。'}
$checked=0
foreach($g in $groups){
    if($g.Groups[1].Value -ne $g.Groups[2].Value -or [int]$g.Groups[3].Value -le 0){throw '存在图标读取或 Shell 菜单创建失败'}
    $checked+=[int]$g.Groups[2].Value
}
if($checked -lt $shellCount){throw '图标读取统计未覆盖原生桌面项目'}
"PASS 原生桌面状态正常，已读取 $checked 个图标并抽样构造 $($groups.Count) 个菜单。交互壁纸响应请在实际壁纸上核对。"
