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
$appFolder='.build\virtual068\app'
if(!$Folder){$Folder=if($Installed -and !$Checks){$appFolder}elseif($Checks){'.build\virtual068\checks'}else{'dist\0.6.8-virtual\栖格桌面'}}
$out=[IO.Path]::GetFullPath((Join-Path $PWD $Folder))
if(!$out.StartsWith("$PWD\dist\0.6.8-virtual\",[StringComparison]::OrdinalIgnoreCase) -and
   !$out.StartsWith("$PWD\.build\virtual068\",[StringComparison]::OrdinalIgnoreCase)){throw 'Unexpected output folder'}
if((!$Installed -or $Checks) -and "$out\".StartsWith("$PWD\$appFolder\",[StringComparison]::OrdinalIgnoreCase)){
    throw 'The installer payload directory is reserved for -Installed builds without -Checks'
}
[void][IO.Directory]::CreateDirectory($out)
foreach($name in 'ExplorerTAP.dll','QiGeTrayPosition.dll','QiGeAppearance.dll','TranslucentTB-LICENSE.md','TranslucentTB-NOTICES.txt','ThirdPartyNotices.txt'){
    Copy-Item -LiteralPath (Join-Path $Runtime $name) -Destination $out -Force
}
Copy-Item -LiteralPath 'docs\TTB-052.md' -Destination $out -Force
$tray=(Get-FileHash -LiteralPath "$out\QiGeTrayPosition.dll").Hash
if($UseReleaseComponent){
    # Reuse only the matching v0.6.5 component when building without MinGW.
    $component=Join-Path $Runtime 'QiGeIconView65.dll'
    if(!(Test-Path -LiteralPath $component -PathType Leaf) -or
       (Get-FileHash -LiteralPath $component -Algorithm SHA256).Hash -ne '7E9CE3329272F4F78D8B1F6C3FEE3E969E019947A168F1A843ECEA97E41C733D'){
        throw 'Missing or unexpected v0.6.5 display component (QiGeIconView65.dll)'
    }
    Copy-Item -LiteralPath $component -Destination $out -Force
}else{
$compiler=(Get-Command g++.exe -CommandType Application).Source
# MinGW otherwise derives the preferred base from the output path. Keep ASLR on
# and make the SHA-256 embedded by the managed build reproducible across folders.
& $compiler -std=c++17 -m64 -O2 -Wall -Wextra -fno-rtti -static -shared -s '-Wl,--no-insert-timestamp,--image-base,0x6c880000' '-Wl,--dynamicbase,--nxcompat,--high-entropy-va' native\virtual\icon-display.cpp -luser32 -lole32 -lshell32 -luuid -lcomctl32 -o "$out\QiGeIconView65.dll"
if($LASTEXITCODE){throw 'Desktop component failed'}
}
$display=(Get-FileHash -LiteralPath "$out\QiGeIconView65.dll" -Algorithm SHA256).Hash
& "$Sdk\dotnet.exe" publish src\QiGe.csproj --nologo -c Release -o $out -p:VirtualPreview=true "-p:VirtualInstalled=$($Installed.IsPresent)" -p:Compact=true "-p:QiGeChecks=$($Checks.IsPresent)" "-p:QiGeDisplayHash=$display" "-p:QiGeLayoutHash=$tray" -p:DebugType=None -p:DebugSymbols=false
if($LASTEXITCODE){throw 'Virtual preview build failed'}
if((Get-Item -LiteralPath "$out\栖格桌面.exe").VersionInfo.FileVersion.Trim() -ne '0.6.8.0'){throw 'Unexpected version'}
if($Installed){Copy-Item -LiteralPath 'docs\USAGE-060.md' -Destination "$out\使用说明.txt" -Force}
elseif(Test-Path -LiteralPath 'docs\USAGE-060.md'){Copy-Item -LiteralPath 'docs\USAGE-060.md' -Destination "$out\测试说明.md" -Force}
Write-Output $out
