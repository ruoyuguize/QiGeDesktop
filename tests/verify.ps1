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
if($data -notmatch 'DesktopHost = True' -or $data -notmatch 'Menu = False' -or $data -notmatch 'Missing = 0\b'){throw '请检查桌面宿主、旧菜单和桌面完整性'}
if($data -notmatch 'Tiles = (\d+) Visible = \1 OnScreen = \1\b'){throw '格子未全部显示在屏幕内'}
if($data -notmatch 'DesktopGrouped = (\d+) LooseVisible = (\d+) Ungrouped = (\d+)'){throw '缺少实际分组信息'}
$grouped=[int]$Matches[1]
$visible=[int]$Matches[2]
$expected=[int]$Matches[3]
$profile=Get-Content -LiteralPath "$HOME\.QiGeDesktop\layout.json" -Raw | ConvertFrom-Json
$sorting=$profile.DesktopSort -in @('name','size','modified')
if($profile.HideGroupedIcons -and ($grouped -gt 0 -or ($sorting -and $expected -gt 0))){
    if($visible -ne $expected -or $data -notmatch 'FWF_NOICONS = True' -or !(Test-Path "$HOME\.QiGeDesktop\restore-icons.pending")){throw '虚拟分组未生效或未分组图标数量异常'}
}else{Write-Warning '没有启用去重或没有桌面项目入格，本次未覆盖虚拟替换。'}
foreach($group in [regex]::Matches($data,'Tool(Tiles|Icons) = (\d+)/(\d+)')){
    if($group.Groups[2].Value -ne $group.Groups[3].Value){throw '存在未排除于 Alt+Tab 的图标或格子窗口'}
}
$groups=[regex]::Matches($data,'Icons = (\d+)/(\d+) SampleMenu = (-?\d+)')
if(!$groups.Count){throw '未找到图标数据'}
foreach($g in $groups){
    if($g.Groups[1].Value -ne $g.Groups[2].Value -or [int]$g.Groups[3].Value -le 0){throw '存在图标读取或 Shell 菜单创建失败'}
}
'PASS 当前桌面状态、图标读取与抽样菜单构造。交互壁纸响应请在实际壁纸上核对。'
