#Requires -Version 7
# Read-only with respect to the desktop, files in tiles and application settings.
param(
    [Parameter(Mandatory)][ValidateSet('active','restored')][string]$State,
    [string]$AppDir = "$PSScriptRoot\..\dist\0.5.16-virtual\栖格桌面",
    [int]$ExpectedGrouped = -1,
    [switch]$Icons
)
$ErrorActionPreference='Stop'
$exe=Get-Item -LiteralPath (Join-Path $AppDir '栖格桌面.exe')
if($exe.VersionInfo.FileVersion.Trim() -ne '0.5.16.0'){throw '需要 0.5.16 测试版。'}
$log=Join-Path $PSScriptRoot ('..\.build\virtual0516\probe-'+[Guid]::NewGuid().ToString('N')+'.txt')
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($log))
$params=@('--probe-readonly')
if($Icons){$params+='--icons'}
$params+='"'+$log+'"'
$probe=Start-Process -FilePath $exe.FullName -ArgumentList $params -WindowStyle Hidden -PassThru
if(!$probe.WaitForExit(45000) -or $probe.ExitCode -ne 0){throw '读取原生桌面失败。'}
$lines=Get-Content -LiteralPath $log
$lines
function Read-Measurement([string]$pattern){
    $m=[regex]::Match(($lines -join "`n"),$pattern,[Text.RegularExpressions.RegexOptions]::Multiline)
    if(!$m.Success){throw "探测报告缺少字段 $pattern"}
    return $m.Groups
}
$shell=Read-Measurement '^Shell = (\d+) Missing = (\d+)'
$region=Read-Measurement '^Virtual region=(\d+) grouped=(\d+) hidden=(\d+) loose=(\d+) visible=(\d+)'
$tiles=Read-Measurement '^Tiles = (\d+) Visible = (\d+) OnScreen = (\d+)'
$grouped=[int]$region[2].Value
if([int]$shell[2].Value -ne 0 -or [int]$shell[1].Value -ne $grouped+[int]$region[4].Value){throw 'Shell 枚举结果不完整。'}
if($ExpectedGrouped -ge 0 -and $grouped -ne $ExpectedGrouped){throw "入格原件数量变化，预期 $ExpectedGrouped，实测 $grouped。"}
if($region[4].Value -ne $region[5].Value){throw '有未入格图标落在裁剪区域。'}
if($lines -notcontains 'NativeListVisible = True'){throw '请在 Windows 中开启显示桌面图标后复测。'}
if($State -eq 'active'){
    if($grouped -lt 1 -or [int]$region[1].Value -lt 2 -or [int]$region[3].Value -ne $grouped){throw '未能确认虚拟收纳生效。'}
    if([int]$tiles[1].Value -lt 1 -or $tiles[1].Value -ne $tiles[3].Value){throw '部分格子不在屏幕内。'}
}elseif([int]$region[1].Value -ne 0 -or [int]$region[3].Value -ne 0 -or [int]$tiles[2].Value -ne 0){
    throw '桌面显示区域或格子可见状态未恢复。'
}
"PASS 0.5.16 $State"
