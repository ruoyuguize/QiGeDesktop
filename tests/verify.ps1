# Inspect the actual installation in the logged-in Windows session. No synthetic input.
param([string]$AppDir,[string]$Output,[switch]$Pure)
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
if($data -notmatch '(?m)^DesktopHost = True\r?$'){throw '未检测到 Windows 桌面宿主'}
if($data -notmatch '(?m)^Shell = (\d+) Missing = (\d+)\r?$'){throw '未读取到 Shell 统计'}
$shellCount=[int]$Matches[1]
$missing=[int]$Matches[2]
# Virtual desktops intentionally detach grouped items from the native view.
# Missing compares disk entries against the view, not against the grouping.
if($data -match '(?m)^Virtual region=0 grouped=(\d+) detached=(\d+) residual=0 loose=(\d+) missingLoose=(\d+)\r?$'){
    $grouped=[int]$Matches[1];$held=[int]$Matches[2];$loose=[int]$Matches[3];$missingLoose=[int]$Matches[4]
    if($loose -ne $shellCount){throw '桌面统计有变化，请等待整理完成后重试'}
    if($Pure){
        if($shellCount -or $held -lt $grouped -or $held -lt $missing){throw '纯净模式下的桌面项目未全部隐藏'}
    }elseif($held -ne $grouped -or $missingLoose -ne 0 -or $missing -gt $held){
        throw '请先恢复正常整理，等待图标稳定后重试。检查纯净模式请加 -Pure。'
    }
    $registered=(Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\QiGeDesktop_is1' -ErrorAction SilentlyContinue).InstallLocation
    if($registered -and (Join-Path $registered '栖格桌面.exe') -eq $exe -and
       (Get-Item -LiteralPath $exe).VersionInfo.FileVersionRaw -ge [version]'0.6.0.0' -and $data -notmatch '(?m)^Menu = True\r?$'){
        throw '当前安装版的桌面右键命令不完整，请检查安装路径和菜单注册'
    }
}elseif($Pure -or $data -match '(?m)^Virtual ' -or $missing -ne 0 -or $data -notmatch '(?m)^Menu = False\r?$'){
    throw '原生桌面或虚拟收纳状态异常，请检查上面的诊断记录'
}
if($Pure){
    if($data -notmatch '(?m)^Tiles = \d+ Visible = 0 OnScreen = 0\r?$'){throw '纯净模式仍显示格子'}
    $tiles=0
}else{
    if($data -notmatch '(?m)^Tiles = (\d+) Visible = \1 OnScreen = \1\r?$'){throw '格子未全部显示在屏幕内'}
    $tiles=[int]$Matches[1]
}
if((Get-Item -LiteralPath $exe).VersionInfo.FileVersionRaw -ge [version]'0.5.1.0' -and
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
