param([string]$Sdk, [switch]$CompileOnly, [switch]$SkipRuntime, [switch]$Zip, [switch]$Stage)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
if (!$Sdk) {
    $cached=Join-Path ([IO.Path]::GetTempPath()) 'deskgrid-sdk-10.0.405-x64'
    if (Test-Path -LiteralPath "$cached\dotnet.exe") {$Sdk=$cached}
    else { $Sdk=Split-Path -Parent (Get-Command dotnet -ErrorAction Stop).Source }
}
$env:DOTNET_ROOT=$Sdk
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1'
$env:DOTNET_NOLOGO='1'
$env:DOTNET_CLI_HOME=Join-Path $PSScriptRoot '.build'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$env:NUGET_PACKAGES=Join-Path $env:DOTNET_CLI_HOME 'packages'
$exe=Join-Path $Sdk 'dotnet.exe'
$dest=Join-Path $PSScriptRoot '栖格桌面'
if($Stage){$dest=Join-Path $env:DOTNET_CLI_HOME 'stage\栖格桌面'}
if($CompileOnly){
  & $exe build src/QiGe.csproj -c Release --nologo
  if ($LASTEXITCODE) {throw 'compile failed'}
  return
}
& $exe publish src/QiGe.csproj -c Release --nologo -o $dest -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE) {throw 'publish failed'}
Copy-Item -LiteralPath "$dest\栖格桌面.exe" -Destination "$dest\壁纸交互测试.exe" -Force
if (!$SkipRuntime) {
  $runtime=Join-Path $dest 'runtime'
  foreach($rel in @('host\fxr','shared\Microsoft.NETCore.App','shared\Microsoft.WindowsDesktop.App')) {
      $v=Get-ChildItem -LiteralPath (Join-Path $Sdk $rel) -Directory | Where-Object {$_.Name -match '^10\.0\.\d+$'} | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1
      if(!$v){throw "Missing runtime: $rel"}
      $parent=Join-Path $runtime $rel
      [void][IO.Directory]::CreateDirectory($parent)
      $to=Join-Path $parent $v.Name
      if (!(Test-Path -LiteralPath $to)) {Copy-Item -LiteralPath $v.FullName -Destination $parent -Recurse -Force}
  }
  foreach ($f in @('LICENSE.txt','ThirdPartyNotices.txt')) { Copy-Item -LiteralPath (Join-Path $Sdk $f) -Destination $runtime -Force }
}
if(Test-Path -LiteralPath 'wallpaper') {Copy-Item -LiteralPath 'wallpaper' -Destination $dest -Force -Recurse}
Copy-Item -LiteralPath 'docs\USAGE.md' -Destination (Join-Path $dest '使用说明.txt') -Force
if($Zip) {
    $file=Join-Path $PSScriptRoot '栖格桌面-0.4.0-win-x64.zip'
    $temp=Join-Path $env:DOTNET_CLI_HOME ([guid]::NewGuid().ToString('n')+'.zip')
    [System.IO.Compression.ZipFile]::CreateFromDirectory($dest,$temp,[IO.Compression.CompressionLevel]::Optimal,$true)
    Move-Item -LiteralPath $temp -Destination $file -Force
    Get-FileHash -LiteralPath $file
}
Write-Output $dest
