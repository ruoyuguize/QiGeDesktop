#Requires -Version 7.0
param([switch]$InstallCheck,[switch]$VirtualInstalled)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$cache=Join-Path $root '.build'
$app=Join-Path $cache $(if($VirtualInstalled){'virtual-installed\栖格桌面'}else{'compact\栖格桌面'})
$project=([xml](Get-Content -LiteralPath "$root\src\QiGe.csproj" -Raw)).Project
$version=if($VirtualInstalled){$project.Choose.When.PropertyGroup.Version}else{$project.PropertyGroup.Version}
$payload=@(
    '栖格桌面.exe','栖格桌面.exe.config','使用说明.txt','ThirdPartyNotices.txt',
    'ExplorerTAP.dll','QiGeAppearance.dll','QiGeTrayPosition.dll',
    'TranslucentTB-LICENSE.md','TranslucentTB-NOTICES.txt','TTB-052.md',
    'Microsoft.Bcl.AsyncInterfaces.dll','System.Buffers.dll','System.IO.Pipelines.dll',
    'System.Memory.dll','System.Numerics.Vectors.dll','System.Runtime.CompilerServices.Unsafe.dll',
    'System.Text.Encodings.Web.dll','System.Text.Json.dll','System.Threading.Tasks.Extensions.dll'
)
if($VirtualInstalled){$payload+='QiGeIconView17.dll'}
foreach($rel in $payload){
    if(!(Test-Path -LiteralPath (Join-Path $app $rel) -PathType Leaf)){
        throw "精简版发布目录缺少 $rel，请先构建 .NET Framework 4.8 版。"
    }
}
foreach($f in Get-ChildItem -LiteralPath $app -Force){
    if($f.PSIsContainer -or $f.Name -notin $payload -or !$f.Length -or $f.LinkType){
        throw "发布目录包含意外或无效文件 $($f.Name)，请使用干净的发布目录。"
    }
}
if((Get-Item -LiteralPath "$app\栖格桌面.exe").VersionInfo.FileVersion -ne "$version.0"){
    throw "精简版文件与项目版本 $version 不一致，请重新构建。"
}
$tapHash=(Get-FileHash -LiteralPath "$app\ExplorerTAP.dll").Hash
$appearanceHash=(Get-FileHash -LiteralPath "$app\QiGeAppearance.dll").Hash
$layoutHash=(Get-FileHash -LiteralPath "$app\QiGeTrayPosition.dll").Hash
if($tapHash -ne 'EE4051D9E1805DC9B940CAA77816423F9CBA31A9F9B5EA51DB840405D365D19C'){
    throw 'ExplorerTAP.dll 与固定的 TranslucentTB 2026.4 组件不一致。'
}
$assembly=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes("$app\栖格桌面.exe"))
if($VirtualInstalled){
    $displayHash=(Get-FileHash -LiteralPath "$app\QiGeIconView17.dll" -Algorithm SHA256).Hash
    # AssemblyMetadata strings are length-prefixed. A 64-character SHA-256 starts with byte 0x40.
    if(!$assembly.Contains("QiGeDisplayHash@$displayHash")){
        throw '虚拟收纳组件与栖格桌面内置的 SHA-256 不匹配，请重新构建。'
    }
}
if(!$assembly.Contains($layoutHash)){
    throw '位置保护组件与栖格桌面内置的 SHA-256 不匹配，请重新构建。'
}
function Get-PinnedFile([string]$Uri,[string]$File,[string]$Hash){
    if(!(Test-Path -LiteralPath $File)){Invoke-WebRequest -Uri $Uri -OutFile $File -TimeoutSec 120}
    if((Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash -ne $Hash){
        throw "构建工具文件校验失败，请检查缓存。$File"
    }
}
$pkg=Join-Path $cache 'tools.innosetup.6.7.3.nupkg'
Get-PinnedFile 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/6.7.3/tools.innosetup.6.7.3.nupkg' $pkg 'F780898E402FF80612CC8D9FCB8C6E02932BD1CB4C900FFDAA31F9341CFB49F4'
$inno=Join-Path $cache 'inno673'
if(!(Test-Path -LiteralPath "$inno\tools\ISCC.exe")){
    [IO.Compression.ZipFile]::ExtractToDirectory($pkg,$inno,$true)
}
$cn=Join-Path $inno 'tools\Languages\ChineseSimplified.isl'
Get-PinnedFile 'https://raw.githubusercontent.com/jrsoftware/issrc/is-6_7_3/Files/Languages/Unofficial/ChineseSimplified.isl' $cn '7D544B9BB1D142CFA11F2E5D3CC8ABE2E55F8E066C5124E3772675AA236E1278'

# Use the original 128-pixel PNG embedded in the app icon.
$ico=[IO.File]::ReadAllBytes("$root\src\qige.ico")
$entry=6
$end=6+16*[BitConverter]::ToUInt16($ico,4)
while($entry -lt $end -and $ico[$entry] -ne 128){$entry+=16}
if($entry -eq $end){throw '应用图标缺少 128 像素的图像。'}
$length=[BitConverter]::ToUInt32($ico,($entry+8))
$offset=[BitConverter]::ToUInt32($ico,($entry+12))
[IO.File]::WriteAllBytes("$cache\wizard-icon.png",$ico[$offset..($offset+$length-1)])
$out=Join-Path $root 'dist'
$name="栖格桌面-$version-安装程序-x64"
$options=@('/Q',"/DAppVersion=$version","/DTapHash=$tapHash","/DAppearanceHash=$appearanceHash","/DLayoutHash=$layoutHash")
if($VirtualInstalled){
    $options+="/DDisplayHash=$displayHash"
    $options+="/DAppHash=$((Get-FileHash -LiteralPath "$app\栖格桌面.exe" -Algorithm SHA256).Hash)"
}
if($InstallCheck){
    $out=Join-Path $cache 'installer-test'
    $name='InstallCheck'
    $options+='/DInstallCheck'
}
[void][IO.Directory]::CreateDirectory($out)
& "$inno\tools\ISCC.exe" @options "/O$out" "/F$name" "$PSScriptRoot\QiGe.iss"
if($LASTEXITCODE){throw '安装程序编译失败。'}
$sha=(Get-FileHash -LiteralPath "$out\$name.exe" -Algorithm SHA256).Hash
[IO.File]::WriteAllText("$out\$name.exe.sha256","$sha  $name.exe"+[Environment]::NewLine)
Write-Output "$out\$name.exe"
Write-Output "SHA256 $sha"
