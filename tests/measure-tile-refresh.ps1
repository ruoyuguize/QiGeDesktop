# Compare WPF control updates with the same generated file paths. No visible
# window, application startup, existing profile, Shell decode or disk scan timing.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$AppDir,
    [ValidateRange(3,101)][int]$Samples=11,
    [ValidateRange(4,500)][int]$Items=500,
    [string]$Output
)
$ErrorActionPreference='Stop'
if(!$Output){$Output=Join-Path $PSScriptRoot '..\.build\tile-bench'}
$app=Get-Item -LiteralPath (Join-Path $AppDir '栖格桌面.exe')
$dir=[IO.Path]::GetFullPath($Output)
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$bin=Join-Path $dir 'TileRefreshBench.exe'
$fixture=Join-Path $dir 'fixtures'
[void][IO.Directory]::CreateDirectory($fixture)
for($i=0;$i -le $Items;$i++){
    $file=Join-Path $fixture ('tile-{0:000}.txt' -f $i)
    if(!(Test-Path -LiteralPath $file)){[IO.File]::Open($file,[IO.FileMode]::CreateNew).Dispose()}
}
$source=Join-Path $PSScriptRoot 'TileRefreshBench.cs'
& "$framework\csc.exe" /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 "/out:$bin" /r:System.Core.dll "/r:$framework\System.Xaml.dll" "/r:$framework\WPF\WindowsBase.dll" "/r:$framework\WPF\PresentationCore.dll" "/r:$framework\WPF\PresentationFramework.dll" $source
if($LASTEXITCODE -ne 0){throw "Benchmark compilation failed ($LASTEXITCODE)"}
$csv=Join-Path $dir ('tile-'+$app.VersionInfo.FileVersion+'-'+$Items+'-'+(Get-Date -Format 'yyyyMMdd-HHmmssfff')+'.csv')
& $bin $app.FullName $fixture $Samples $Items | Tee-Object -FilePath $csv
if($LASTEXITCODE -ne 0){throw "Benchmark failed ($LASTEXITCODE)"}
"Report $csv"
