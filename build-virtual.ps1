#Requires -Version 7
param([string]$Sdk,[string]$Runtime,[switch]$Checks,[string]$Folder,[switch]$Installed,[switch]$UseReleaseComponent)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
if(!$Sdk){$Sdk=Split-Path -Parent (Get-Command dotnet -ErrorAction Stop).Source}
$env:DOTNET_ROOT=$Sdk
$env:DOTNET_CLI_HOME=Join-Path $PWD '.build'
$env:NUGET_PACKAGES=Join-Path $env:DOTNET_CLI_HOME 'packages'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$env:DOTNET_NOLOGO='1'
if(!$Runtime){$Runtime=Join-Path $PWD '.build\compact\栖格桌面'}
if(!$Folder){$Folder=if($Installed -and !$Checks){'.build\virtual-installed\栖格桌面'}elseif($Checks){'.build\virtual062\checks'}else{'dist\0.6.2-virtual\栖格桌面'}}
$out=[IO.Path]::GetFullPath((Join-Path $PWD $Folder))
if(!$out.StartsWith("$PWD\dist\0.6.2-virtual\",[StringComparison]::OrdinalIgnoreCase) -and
   !($Installed -and !$Checks -and $out -eq "$PWD\.build\virtual-installed\栖格桌面") -and
   !$out.StartsWith("$PWD\.build\virtual062\",[StringComparison]::OrdinalIgnoreCase)){throw 'Unexpected output folder'}
[void][IO.Directory]::CreateDirectory($out)
foreach($name in 'ExplorerTAP.dll','QiGeTrayPosition.dll','QiGeAppearance.dll','TranslucentTB-LICENSE.md','TranslucentTB-NOTICES.txt','ThirdPartyNotices.txt'){
    Copy-Item -LiteralPath (Join-Path $Runtime $name) -Destination $out -Force
}
Copy-Item -LiteralPath 'docs\TTB-052.md' -Destination $out -Force
$tray=(Get-FileHash -LiteralPath "$out\QiGeTrayPosition.dll").Hash
if($UseReleaseComponent){
    # v0.5.17 ships the same display component. Pin that exact binary for builds without MinGW.
    $component=Join-Path $Runtime 'QiGeIconView17.dll'
    if((Get-FileHash -LiteralPath $component).Hash -ne '12648294CCF2B546AADE31160FCB290F13F96B6DDD5A3A15E8DD11C0B77EBE20'){
        throw 'Unexpected v0.5.17 display component'
    }
    Copy-Item -LiteralPath $component -Destination $out -Force
}else{
$compiler=(Get-Command g++.exe -CommandType Application).Source
# MinGW otherwise derives the preferred base from the output path. Keep ASLR on
# and make the SHA-256 embedded by the managed build reproducible across folders.
& $compiler -std=c++17 -m64 -O2 -Wall -Wextra -fno-rtti -static -shared -s '-Wl,--no-insert-timestamp,--image-base,0x6c880000' '-Wl,--dynamicbase,--nxcompat,--high-entropy-va' native\virtual\icon-display.cpp -luser32 -lole32 -lshell32 -luuid -o "$out\QiGeIconView17.dll"
if($LASTEXITCODE){throw 'Desktop component failed'}
}
$display=(Get-FileHash -LiteralPath "$out\QiGeIconView17.dll").Hash
& "$Sdk\dotnet.exe" publish src\QiGe.csproj --nologo -c Release -o $out -p:VirtualPreview=true "-p:VirtualInstalled=$($Installed.IsPresent)" -p:Compact=true "-p:QiGeChecks=$($Checks.IsPresent)" "-p:QiGeDisplayHash=$display" "-p:QiGeLayoutHash=$tray" -p:DebugType=None -p:DebugSymbols=false
if($LASTEXITCODE){throw 'Virtual preview build failed'}
if((Get-Item -LiteralPath "$out\栖格桌面.exe").VersionInfo.FileVersion.Trim() -ne '0.6.2.0'){throw 'Unexpected version'}
if($Installed){Copy-Item -LiteralPath 'docs\USAGE-060.md' -Destination "$out\使用说明.txt" -Force}
elseif(Test-Path -LiteralPath 'docs\USAGE-060.md'){Copy-Item -LiteralPath 'docs\USAGE-060.md' -Destination "$out\测试说明.md" -Force}
Write-Output $out
