param([string]$AppDir,[string]$Output,[switch]$TestWeb)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(!$AppDir){$AppDir=Join-Path $root '栖格桌面'}
if(!$Output){$Output=Join-Path $root '.build\qa'}
[void][IO.Directory]::CreateDirectory($Output)
$exe=Join-Path $AppDir '栖格桌面.exe'
$p=Start-Process -WindowStyle Hidden -FilePath $exe -ArgumentList @('--verify',('"'+$Output+'"')) -PassThru
if(!$p.WaitForExit(45000)){throw "Test timeout (PID $($p.Id))"}
Get-Content -LiteralPath (Join-Path $Output 'verification.txt') -Encoding UTF8
if($p.ExitCode){throw "Desktop test exit $($p.ExitCode)"}
if($TestWeb){
    Push-Location $root
    try{& node tests/wallpaper.test.cjs; if($LASTEXITCODE){throw 'Web test failed'}}finally{Pop-Location}
}
