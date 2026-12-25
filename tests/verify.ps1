param([string]$AppDir,[string]$Output,[switch]$TestWeb)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(!$AppDir){$AppDir=Join-Path $root '.build\compact\栖格桌面'}
if(!$Output){$Output=Join-Path $root '.build\qa'}
$Output=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
[void][IO.Directory]::CreateDirectory($Output)
$exe=Join-Path $AppDir '栖格桌面.exe'
if(!(Test-Path -LiteralPath $exe -PathType Leaf)){throw "未找到 $exe。请先运行 .\build.ps1，或用 -AppDir 指定待测程序目录。"}
$exe=(Resolve-Path -LiteralPath $exe).Path
$p=Start-Process -WindowStyle Hidden -FilePath $exe -ArgumentList @('--verify',('"'+$Output+'"')) -PassThru
if(!$p.WaitForExit(45000)){throw "Test timeout (PID $($p.Id))"}
Get-Content -LiteralPath (Join-Path $Output 'verification.txt') -Encoding UTF8
if($p.ExitCode){throw "Desktop test exit $($p.ExitCode)"}
if($TestWeb){
    Push-Location $root
    try{& node tests/wallpaper.test.cjs $Output; if($LASTEXITCODE){throw 'Web test failed'}}finally{Pop-Location}
}
