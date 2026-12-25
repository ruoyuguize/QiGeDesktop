#Requires -Version 7.0
# Build a separate app ID and a simulated desktop. Never deploy the production installer here.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$base=Join-Path $root '.build\installer-test'
$setup=Join-Path $base 'InstallCheck.exe'
$dir=Join-Path $base ('测试 自选位置 '+[guid]::NewGuid().ToString('N').Substring(0,8))
$uninstall=Join-Path $dir 'unins000.exe'
$app=Join-Path $dir '栖格桌面.exe'
$name='栖格桌面 安装验证'
$startLink=Join-Path ([Environment]::GetFolderPath('Programs')) "$name.lnk"
$desktopLink=Join-Path $dir "测试桌面\$name.lnk"
$reg='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\QiGeDesktop.InstallerTest_is1'
if((Test-Path -LiteralPath $reg) -or (Test-Path -LiteralPath $startLink) -or (Test-Path -LiteralPath $dir)){
    throw '已有安装验证记录，停止以免覆盖。'
}
& "$root\installer\compile.ps1" -InstallCheck
function Assert-QiGe([bool]$test,[string]$label){
    if(!$test){throw "FAIL $label"}
    Write-Output "PASS $label"
}
function Invoke-QiGeSetup([int]$desktop,[switch]$withInstance){
    $argsList=@('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/DIR=""$dir""","/DESKTOPICON=$desktop","/LOG=""$base\install-$desktop.log""")
    if($withInstance){
        $mutex=[Threading.Mutex]::new($false,'Local\QiGe.Desktop.InstallerTest.V1')
        $quit=[Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::AutoReset,'Local\QiGe.Desktop.InstallerTest.Quit')
    }
    try{
        $proc=Start-Process -FilePath $setup -ArgumentList $argsList -WindowStyle Hidden -PassThru
        if($withInstance){$sent=$quit.WaitOne(15000)}
    }finally{
        if($withInstance){$mutex.Dispose();$quit.Dispose()}
    }
    if(!$proc.WaitForExit(60000)){throw '测试安装超时'}
    Assert-QiGe ($proc.ExitCode -eq 0) "自定义路径安装，桌面快捷方式选项 $desktop，退出码 $($proc.ExitCode)"
    if($withInstance){Assert-QiGe $sent '通过正常退出事件通知独立测试实例'}
}
try{
    Invoke-QiGeSetup 1 -withInstance
    $entry=Get-ItemProperty -LiteralPath $reg
    Assert-QiGe (($entry.InstallLocation.TrimEnd('\') -eq $dir) -and ($entry.DisplayName -eq $name)) 'Windows 已安装应用登记正确'
    $shell=New-Object -ComObject WScript.Shell
    $start=$shell.CreateShortcut($startLink)
    $desktop=$shell.CreateShortcut($desktopLink)
    Assert-QiGe (($start.TargetPath -eq $app) -and ($start.Arguments -eq '--settings')) '开始菜单快捷方式指向设置中心'
    Assert-QiGe ($desktop.TargetPath -eq $app) '勾选时在模拟桌面创建快捷方式'
    $listed=$false
    for($i=0;$i -lt 12 -and !$listed;$i++){
        Start-Sleep -Milliseconds 500
        $listed=[bool](Get-StartApps -Name $name)
    }
    Assert-QiGe $listed 'Windows 开始菜单应用列表可以按名查到测试应用'
    $source=Join-Path $root '.build\compact\栖格桌面'
    $legacy=@('runtime','栖格桌面.dll','栖格桌面.deps.json','栖格桌面.runtimeconfig.json')
    foreach($item in $legacy){
        Assert-QiGe (!(Test-Path -LiteralPath (Join-Path $dir $item))) "精简安装不含 $item"
    }
    $config=[xml](Get-Content -LiteralPath "$app.config" -Raw)
    Assert-QiGe ($config.configuration.startup.supportedRuntime.sku -eq '.NETFramework,Version=v4.8') '使用 Windows 的 .NET Framework 4.8'
    $count=0
    foreach($f in Get-ChildItem -LiteralPath $source -Recurse -File){
        $copy=Join-Path $dir ([IO.Path]::GetRelativePath($source,$f.FullName))
        if((Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath $f.FullName).Hash){throw "文件不一致 $copy"}
        $count++
    }
    Write-Output "PASS $count 个安装文件逐一校验"
    Invoke-QiGeSetup 0
    Assert-QiGe (!(Test-Path -LiteralPath $desktopLink) -and (Test-Path -LiteralPath $startLink)) '取消桌面快捷方式后仍保留开始菜单'
}finally{
    if((Test-Path -LiteralPath $uninstall) -and ((Get-ItemProperty -LiteralPath $reg).InstallLocation.TrimEnd('\') -eq $dir)){
        $proc=Start-Process -FilePath $uninstall -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/LOG=""$base\uninstall.log""" -WindowStyle Hidden -Wait -PassThru
        Assert-QiGe ($proc.ExitCode -eq 0) '测试应用卸载完成'
        Assert-QiGe (!(Test-Path -LiteralPath $app) -and !(Test-Path -LiteralPath $reg) -and !(Test-Path -LiteralPath $startLink)) '测试程序、注册信息、开始菜单入口已移除'
    }
}
