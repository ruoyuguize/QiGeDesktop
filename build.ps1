param([string]$Sdk, [switch]$CompileOnly, [switch]$SkipRuntime, [switch]$Zip, [switch]$Stage, [switch]$Installer, [switch]$FullRuntime)
$ErrorActionPreference='Stop'
if($Installer -and $CompileOnly){throw '生成安装程序需要完整发布，请移除 -CompileOnly。'}
Set-Location -LiteralPath $PSScriptRoot
if (!$Sdk) {
    $cached=Join-Path ([IO.Path]::GetTempPath()) 'deskgrid-sdk-10.0.405-x64'
    if (Test-Path -LiteralPath "$PSScriptRoot\.build\dotnet\dotnet.exe") {$Sdk=Join-Path $PSScriptRoot '.build\dotnet'}
    elseif (Test-Path -LiteralPath "$cached\dotnet.exe") {$Sdk=$cached}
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
if($FullRuntime -and $Installer){throw '安装版使用系统 .NET Framework，请移除 -FullRuntime。'}
if(!$FullRuntime){$dest=Join-Path $env:DOTNET_CLI_HOME 'compact\栖格桌面'}
elseif($Stage){$dest=Join-Path $env:DOTNET_CLI_HOME 'stage\栖格桌面'}
$target="-p:Compact=$(!$FullRuntime)"
$engine=Join-Path $env:DOTNET_CLI_HOME 'appearance'
& "$PSScriptRoot\native\ttb\build.ps1" -Output $engine
$layoutHash=(Get-FileHash -LiteralPath "$engine\QiGeTrayPosition.dll" -Algorithm SHA256).Hash
if($CompileOnly){
  & $exe build src/QiGe.csproj -c Release --nologo $target
  if ($LASTEXITCODE) {throw 'compile failed'}
  return
}
& $exe publish src/QiGe.csproj -c Release --nologo -o $dest $target -p:QiGeLayoutHash=$layoutHash -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE) {throw 'publish failed'}
if (!$FullRuntime) {
  $notices=Get-Content -Raw -LiteralPath 'installer\dependencies.txt'
  $assets=Get-Content -LiteralPath 'src\obj\project.assets.json' -Raw|ConvertFrom-Json -AsHashtable
  $seen=@{}
  foreach($lib in $assets.libraries.Values){
    $file=Join-Path $env:NUGET_PACKAGES "$($lib.path)\THIRD-PARTY-NOTICES.TXT"
    if(Test-Path -LiteralPath $file){
      $hash=(Get-FileHash -LiteralPath $file).Hash
      if(!$seen[$hash]){$notices+=[Environment]::NewLine+(Get-Content -LiteralPath $file -Raw);$seen[$hash]=$true}
    }
  }
  [IO.File]::WriteAllText("$dest\ThirdPartyNotices.txt",$notices)
} elseif (!$SkipRuntime) {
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
# A previous staging directory can still contain the retired lab.
foreach ($name in '壁纸交互测试.exe','壁纸交互测试.exe.config','栖格还原助手.exe') {
    $retired=Join-Path $dest $name
    if (Test-Path -LiteralPath $retired -PathType Leaf) {Remove-Item -LiteralPath $retired}
}
foreach($item in 'QiGeAppearance.dll','QiGeTrayPosition.dll','ExplorerTAP.dll','TranslucentTB-LICENSE.md','TranslucentTB-NOTICES.txt'){
    Copy-Item -LiteralPath (Join-Path $engine $item) -Destination $dest -Force
}
if(Test-Path -LiteralPath "$dest\TranslucentTB.exe"){throw '发布目录存在独立版 TranslucentTB，请使用干净的输出目录。'}
Copy-Item -LiteralPath 'docs\TTB-052.md' -Destination $dest -Force
Copy-Item -LiteralPath 'docs\USAGE.md' -Destination (Join-Path $dest '使用说明.txt') -Force
if($Zip) {
    $version=([xml](Get-Content -LiteralPath 'src\QiGe.csproj' -Raw)).Project.PropertyGroup.Version
    $suffix=if($FullRuntime){'-dotnet10'}else{''}
    $file=Join-Path $PSScriptRoot "栖格桌面-$version-win-x64$suffix.zip"
    $temp=Join-Path $env:DOTNET_CLI_HOME ([guid]::NewGuid().ToString('n')+'.zip')
    [System.IO.Compression.ZipFile]::CreateFromDirectory($dest,$temp,[IO.Compression.CompressionLevel]::Optimal,$true)
    Move-Item -LiteralPath $temp -Destination $file -Force
    Get-FileHash -LiteralPath $file
}
if($Installer){ & "$PSScriptRoot\installer\compile.ps1" }
Write-Output $dest
