#Requires -Version 7
# Read-only with respect to the desktop, files in tiles and application settings.
param(
    [Parameter(Mandatory)][ValidateSet('active','restored')][string]$State,
    [string]$AppDir = "$PSScriptRoot\..\dist\0.5.17-virtual\栖格桌面",
    [int]$ExpectedGrouped = -1,
    [switch]$Icons
)
$ErrorActionPreference='Stop'
$exe=Get-Item -LiteralPath (Join-Path $AppDir '栖格桌面.exe')
if($exe.VersionInfo.FileVersion.Trim() -ne '0.5.17.0'){throw '需要 0.5.17 测试版。'}
$log=Join-Path $PSScriptRoot ('..\.build\virtual0517\probe-'+[Guid]::NewGuid().ToString('N')+'.txt')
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
$view=Read-Measurement '^Virtual region=(\d+) grouped=(\d+) detached=(\d+) residual=(\d+) loose=(\d+) missingLoose=(\d+)'
$tiles=Read-Measurement '^Tiles = (\d+) Visible = (\d+) OnScreen = (\d+)'
$grouped=[int]$view[2].Value
$held=[int]$view[3].Value
$residual=[int]$view[4].Value
$loose=[int]$view[5].Value
if([int]$view[1].Value -ne 0){throw '检测到桌面裁剪，无法确认命中范围。'}
if([int]$view[6].Value -ne 0 -or [int]$shell[1].Value -ne ($residual+$loose)){throw '有格外原件缺失或视图数量异常。'}
if($ExpectedGrouped -ge 0 -and $grouped -ne $ExpectedGrouped){throw "入格数量变化，预期 $ExpectedGrouped，实测 $grouped。"}
if($lines -notcontains 'NativeListVisible = True'){throw '请在 Windows 中开启显示桌面图标后复测。'}
if($State -eq 'active'){
    if($grouped -lt 1 -or $held -ne $grouped -or $residual -ne 0){
        throw '已入格图标仍可能参与桌面命中和排序。'
    }
    if([int]$tiles[1].Value -lt 1 -or $tiles[1].Value -ne $tiles[3].Value){throw '部分格子不在屏幕内。'}
}elseif($held -ne 0 -or $residual -ne $grouped -or [int]$tiles[2].Value -ne 0 -or [int]$shell[2].Value -ne 0){
    throw '已入格原件尚未全部恢复到桌面视图。'
}
"PASS 0.5.17 $State"
