#Requires -Version 7.0
param([switch]$InstallCheck)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$cache=Join-Path $root '.build'
$app=Join-Path $cache 'compact\栖格桌面'
$version=([xml](Get-Content -LiteralPath "$root\src\QiGe.csproj" -Raw)).Project.PropertyGroup.Version
foreach($rel in '栖格桌面.exe','栖格桌面.exe.config','壁纸交互测试.exe','壁纸交互测试.exe.config','System.Text.Json.dll','使用说明.txt','wallpaper\index.html'){
    if(!(Test-Path -LiteralPath (Join-Path $app $rel) -PathType Leaf)){
        throw "精简版发布目录缺少 $rel，请先构建 .NET Framework 4.8 版。"
    }
}
foreach($exe in '栖格桌面.exe','壁纸交互测试.exe'){
    if((Get-Item -LiteralPath "$app\$exe").VersionInfo.FileVersion -ne "$version.0"){
        throw "精简版文件与项目版本 $version 不一致，请重新构建。$exe"
    }
}
foreach($rel in 'runtime','栖格桌面.dll','栖格桌面.deps.json','栖格桌面.runtimeconfig.json'){
    if(Test-Path -LiteralPath (Join-Path $app $rel)){
        throw "精简版发布目录中混有旧版文件 $rel，请使用干净目录构建。"
    }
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
$options=@('/Q',"/DAppVersion=$version")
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
