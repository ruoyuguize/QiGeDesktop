#Requires -Version 7.0
# Build a separate app ID and a simulated desktop. Never deploy the production installer here.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$base=Join-Path $root '.build\installer-test'
$setup=Join-Path $base 'InstallCheck.exe'
$dir=Join-Path $base ('测试 自选位置 '+[guid]::NewGuid().ToString('N').Substring(0,8))
$uninstall=Join-Path $dir 'unins000.exe'
$app=Join-Path $dir '栖格桌面.exe'
$helper=Join-Path $dir '栖格还原助手.exe'
$name='栖格桌面 安装验证'
$restoreName='栖格桌面还原 安装验证'
$startLink=Join-Path ([Environment]::GetFolderPath('Programs')) "$name.lnk"
$legacyMenu=Join-Path $dir '测试开始菜单'
$restoreLink=Join-Path $legacyMenu "$restoreName.lnk"
$helperFixture='QiGeDesktop.InstallerTest 0.5.14 helper'
$desktopLink=Join-Path $dir "测试桌面\$name.lnk"
$desktopRestore=Join-Path $dir "测试桌面\$restoreName.lnk"
$reg='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\QiGeDesktop.InstallerTest_is1'
$runKey='HKCU:\Software\QiGeDesktop.InstallerTest'
$runName='QiGe.Desktop.InstallerTest'
$testUser=Join-Path $dir '测试用户'
$dataDirs=@("$testUser\.QiGeDesktop","$testUser\Local\QiGeDesktop")
$marker=Join-Path $dataDirs[0] 'restore-icons.pending'
$token=[guid]::NewGuid().ToString('N')
$owned=@('layout.json','layout.json.bak','before-sort.json','before-sort.json.bak','error.log','taskbar.json',"taskbar.json.$token.tmp",'audio.json',"audio.json.$token.tmp",
         'desktop-return.json',"desktop-return.json.$token.tmp",'desktop-return.json.damaged-20261225-153045123',
         'desktop-owner.txt',"desktop-owner.txt.$token.tmp",
         'taskbar-engine.txt',"taskbar-engine.txt.$token.tmp",
         'layout.json.damaged-20261225-153045123',"layout.json.$token.tmp","before-sort.json.$token.tmp")
$keep=@('我的笔记.txt','导出布局.json','layout.json.bak.old','layout.json.damaged-20261225-15304512X','desktop-return.json.mine.tmp',
        "layout.json.$($token.Substring(1))z.tmp",'before-sort.json.mine.tmp','audio.json.mine.tmp','error.log.bak',
        '子目录\layout.json','子目录\before-sort.json','子目录\error.log')
$original=Join-Path $testUser '栖格文件\旧分组\原件.txt'
$component=Join-Path $dataDirs[0] 'Taskbar\2026.4-x64'
$assets=@('TranslucentTB.exe','ExplorerHooks.dll','ExplorerTAP.dll','Xaml.dll','ProgramLog.dll','resources.pri','settings.json',
          'Assets\SplashScreen.jpeg','Assets\SplashScreen.scale-400.jpeg')
if((Test-Path -LiteralPath $reg) -or (Test-Path -LiteralPath $startLink) -or (Test-Path -LiteralPath $restoreLink) -or (Test-Path -LiteralPath $dir) -or
   (Test-Path -LiteralPath $runKey)){
    throw '已有安装验证记录，停止以免覆盖。'
}
& "$root\installer\compile.ps1" -InstallCheck
function Assert-QiGe([bool]$test,[string]$label){
    if(!$test){throw "FAIL $label"}
    Write-Output "PASS $label"
}
function Invoke-QiGeSetup([int]$desktop,[switch]$withInstance,[switch]$previewInstance,[switch]$withGuard,[string]$log="install-$desktop"){
    $argsList=@('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/DIR=""$dir""","/DESKTOPICON=$desktop","/LOG=""$base\$log.log""")
    $mutex=$quit=$guard=$waiting=$null
    try{
        if($withInstance){
            $mutex=[Threading.Mutex]::new($false,"Local\$runName.V1")
            $eventName=if($previewInstance){"Local\$runName.Preview050.Quit"}else{"Local\$runName.Quit"}
            $quit=[Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::AutoReset,$eventName)
        }
        if($withGuard){
            $guard=[Threading.Mutex]::new($false,"Local\$runName.GuardAlive")
            $waiting=[Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::AutoReset,"Local\$runName.GuardAlive.Waiting")
        }
        $proc=Start-Process -FilePath $setup -ArgumentList $argsList -WindowStyle Hidden -PassThru
        if($withInstance){
            $sent=$quit.WaitOne(15000)
            $mutex.Dispose()
            $mutex=$null
        }
        if($withGuard){$waited=$waiting.WaitOne(15000) -and !$proc.HasExited}
    }finally{
        foreach($handle in $mutex,$quit,$guard,$waiting){if($handle){$handle.Dispose()}}
    }
    if(!$proc.WaitForExit(60000)){throw '测试安装超时'}
    Assert-QiGe ($proc.ExitCode -eq 0) "自定义路径安装，桌面快捷方式选项 $desktop，退出码 $($proc.ExitCode)"
    if($withInstance){Assert-QiGe $sent '通过正常退出事件通知独立测试实例'}
    if($withGuard){Assert-QiGe $waited "安装程序等待旧版模拟还原助手退出，主程序曾运行 $withInstance"}
}
function Test-QiGeLegacyUpgrade([string]$scenario,[string]$target,[string]$arguments,[switch]$unknownHelper,[switch]$withGuard){
    # The private uninstaller registry entry and both fixtures belong to this test run.
    if((Get-ItemProperty -LiteralPath $reg).InstallLocation.TrimEnd('\') -ne $dir -or
       (Test-Path -LiteralPath $helper) -or (Test-Path -LiteralPath $restoreLink)){
        throw '无法确认模拟旧版安装目录为空，停止创建旧版测试文件。'
    }
    [void][IO.Directory]::CreateDirectory($legacyMenu)
    $sample=if($unknownHelper){$token}else{$helperFixture}
    $helperHash=$linkHash=$null
    try{
        [IO.File]::WriteAllText($helper,$sample,[Text.UTF8Encoding]::new($false))
        $helperHash=(Get-FileHash -LiteralPath $helper).Hash
        $shortcut=$shell.CreateShortcut($restoreLink)
        $shortcut.TargetPath=$target
        $shortcut.Arguments=$arguments
        $shortcut.WorkingDirectory=$dir
        $shortcut.Save()
        $linkHash=(Get-FileHash -LiteralPath $restoreLink).Hash
        Set-ItemProperty -LiteralPath $reg -Name DisplayVersion -Value '0.5.14'
        Invoke-QiGeSetup 0 -withGuard:$withGuard -log "upgrade-$scenario"
        if($unknownHelper){
            Assert-QiGe ((Get-FileHash -LiteralPath $helper).Hash -eq $helperHash) '保留哈希不符的同名程序'
        }else{
            Assert-QiGe (!(Test-Path -LiteralPath $helper)) '覆盖升级移除确认属于旧版的还原助手'
        }
        if($target -eq $app -and $arguments -ceq '--restore'){
            Assert-QiGe (!(Test-Path -LiteralPath $restoreLink)) '覆盖升级移除指向旧版栖格还原命令的快捷方式'
        }else{
            Assert-QiGe ((Get-FileHash -LiteralPath $restoreLink).Hash -eq $linkHash) "保留目标或参数不符的同名入口 $scenario"
        }
    }finally{
        if($linkHash -and [IO.File]::Exists($restoreLink) -and (Get-FileHash -LiteralPath $restoreLink).Hash -eq $linkHash){
            Remove-Item -LiteralPath $restoreLink
        }
        if($helperHash -and [IO.File]::Exists($helper) -and (Get-FileHash -LiteralPath $helper).Hash -eq $helperHash){
            Remove-Item -LiteralPath $helper
        }
        if(![IO.Directory]::GetFileSystemEntries($legacyMenu).Length){[IO.Directory]::Delete($legacyMenu,$false)}
    }
}
function New-QiGeFixtures {
    if(Test-Path -LiteralPath $testUser){throw '测试用户目录已存在，停止以免覆盖。'}
    foreach($folder in $dataDirs){
        [void][IO.Directory]::CreateDirectory("$folder\子目录")
        foreach($leaf in $owned+$keep){[IO.File]::WriteAllText((Join-Path $folder $leaf),$token)}
    }
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($original))
    [IO.File]::WriteAllText($original,$token)
    [void][IO.Directory]::CreateDirectory("$component\Assets")
    foreach($file in $assets+@('保留.txt')){[IO.File]::WriteAllText("$component\$file",$token)}
}
function Assert-QiGeFixtures([bool]$purged){
    foreach($file in $assets){
        if((Test-Path -LiteralPath "$component\$file") -ne (Test-Path -LiteralPath $marker)){throw "FAIL 可选组件未按预期清理 $file"}
    }
    Assert-QiGe ([IO.File]::ReadAllText("$component\保留.txt") -ceq $token) '组件清理保留未知文件，受阻时不删除组件'
    foreach($folder in $dataDirs){
        foreach($leaf in $owned+$keep){
            $path=Join-Path $folder $leaf
            if($purged -and $leaf -in $owned){
                if(Test-Path -LiteralPath $path){throw "FAIL 应清理的文件仍在 $path"}
            }elseif(![IO.File]::Exists($path) -or [IO.File]::ReadAllText($path) -cne $token){
                throw "FAIL 应保留的文件被移除或更改 $path"
            }
        }
    }
    Assert-QiGe ([IO.File]::ReadAllText($original) -ceq $token) '旧版收纳目录中的原件内容未变'
    if($purged){Write-Output 'PASS 新旧目录只清理指定文件，未知文件、仿冒名称、子目录全部保留'}
    else{Write-Output 'PASS 新旧目录的配置、备份、日志及用户文件均原样保留'}
}
function Remove-QiGeFixtures {
    # Delete only files created by this run. Never recursively remove an installation tree.
    if([IO.File]::Exists($original) -and [IO.File]::ReadAllText($original) -ceq $token){Remove-Item -LiteralPath $original}
    foreach($folder in $dataDirs){
        foreach($leaf in $owned+$keep){
            $path=Join-Path $folder $leaf
            if([IO.File]::Exists($path) -and [IO.File]::ReadAllText($path) -ceq $token){Remove-Item -LiteralPath $path}
        }
    }
    foreach($file in $assets+@('保留.txt')){
        $candidate="$component\$file"
        if([IO.File]::Exists($candidate) -and [IO.File]::ReadAllText($candidate) -ceq $token){Remove-Item -LiteralPath $candidate}
    }
    foreach($folder in @("$component\Assets",$component,"$($dataDirs[0])\Taskbar","$testUser\栖格文件\旧分组","$testUser\栖格文件","$($dataDirs[0])\子目录",
                         "$($dataDirs[1])\子目录",$dataDirs[0],$dataDirs[1],"$testUser\Local",$testUser,"$dir\测试桌面",$dir)){
        if([IO.Directory]::Exists($folder) -and ![IO.Directory]::GetFileSystemEntries($folder).Length){
            [IO.Directory]::Delete($folder,$false)
        }
    }
}
function Invoke-QiGeUninstall([string]$log,[switch]$purge,[switch]$blocked){
    if(!(Test-Path -LiteralPath $uninstall) -or (Get-ItemProperty -LiteralPath $reg).InstallLocation.TrimEnd('\') -ne $dir){
        throw '无法核对隔离安装路径，停止卸载。'
    }
    $options=@('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/LOG=""$base\$log.log""")
    if($purge){$options+='/PURGEDATA=1'}
    $proc=Start-Process -FilePath $uninstall -ArgumentList $options -WindowStyle Hidden -Wait -PassThru
    if($blocked){
        Assert-QiGe ((Test-Path -LiteralPath $app) -and (Test-Path -LiteralPath $reg) -and
                     (Test-Path -LiteralPath $uninstall) -and [IO.File]::ReadAllText($marker) -ceq $token) '恢复标记阻止清理和卸载'
        return
    }
    Assert-QiGe ($proc.ExitCode -eq 0) "测试应用卸载完成 $log"
    foreach($path in @($app,$helper,$reg,$startLink,$restoreLink,$desktopLink,$desktopRestore,$uninstall,"$dir\unins000.dat")){
        if(Test-Path -LiteralPath $path){throw "FAIL 测试卸载残留 $path"}
    }
    foreach($file in Get-ChildItem -LiteralPath $source -Recurse -File){
        $copy=Join-Path $dir ([IO.Path]::GetRelativePath($source,$file.FullName))
        if(Test-Path -LiteralPath $copy){throw "FAIL 安装文件仍在 $copy"}
    }
    Write-Output 'PASS 安装文件、卸载器、注册项和快捷方式均已移除'
}
$source=Join-Path $root '.build\compact\栖格桌面'
try{
    Invoke-QiGeSetup 1 -withInstance -withGuard
    $entry=Get-ItemProperty -LiteralPath $reg
    Assert-QiGe (($entry.InstallLocation.TrimEnd('\') -eq $dir) -and ($entry.DisplayName -eq $name)) 'Windows 已安装应用登记正确'
    $shell=New-Object -ComObject WScript.Shell
    $start=$shell.CreateShortcut($startLink)
    $desktop=$shell.CreateShortcut($desktopLink)
    Assert-QiGe (($start.TargetPath -eq $app) -and ($start.Arguments -eq '--settings')) '开始菜单快捷方式指向设置中心'
    Assert-QiGe (!(Test-Path -LiteralPath $helper) -and !(Test-Path -LiteralPath "$helper.config")) '全新安装没有独立还原程序'
    Assert-QiGe (!(Test-Path -LiteralPath $desktopRestore) -and !(Test-Path -LiteralPath $restoreLink)) '桌面和开始菜单不再创建还原入口'
    Assert-QiGe ($desktop.TargetPath -eq $app) '勾选时在模拟桌面创建快捷方式'
    $listed=$false
    for($i=0;$i -lt 12 -and !$listed;$i++){
        Start-Sleep -Milliseconds 500
        $listed=[bool](Get-StartApps -Name $name)
    }
    Assert-QiGe $listed 'Windows 开始菜单应用列表可以查到设置入口'
    Assert-QiGe (!(Get-StartApps -Name $restoreName)) 'Windows 开始菜单没有独立的模拟还原入口'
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
    Assert-QiGe (!(Test-Path -LiteralPath $runKey)) '全新安装不添加自启项'
    # The test setup uses a private registry key, never Windows' Run key.
    [void](New-Item -Path $runKey -ErrorAction Stop)
    $before='"'+$dir+'\旧版\栖格桌面.exe" --startup'
    $after='"'+$app+'" --startup'
    [void](New-ItemProperty -LiteralPath $runKey -Name $runName -Value $before -PropertyType String)
    New-QiGeFixtures
    $locked=@()
    try{
        foreach($dll in 'QiGeTrayPosition.dll','ExplorerTAP.dll','QiGeAppearance.dll'){
            $locked+=[IO.File]::Open("$dir\$dll",[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
        }
        Invoke-QiGeSetup 0 -withInstance -previewInstance
    }finally{
        foreach($handle in $locked){$handle.Dispose()}
    }
    Test-QiGeLegacyUpgrade -scenario 'other-arguments' -target $app -arguments '--settings' -unknownHelper
    Test-QiGeLegacyUpgrade -scenario 'other-target' -target $uninstall -arguments '--restore'
    Test-QiGeLegacyUpgrade -scenario 'guard-only' -target $app -arguments '--restore' -withGuard
    Assert-QiGe ((Get-ItemPropertyValue -LiteralPath $runKey -Name $runName) -eq $after) '升级时更新已启用的模拟启动项'
    Assert-QiGe ([IO.File]::ReadAllText("$($dataDirs[0])\layout.json") -ceq $token -and
                 [IO.File]::ReadAllText("$($dataDirs[0])\taskbar.json") -ceq $token) '组件被占用时跳过相同文件，原布局和任务栏设置保留'
    Assert-QiGe (!(Test-Path -LiteralPath $desktopLink) -and !(Test-Path -LiteralPath $desktopRestore) -and
                 (Test-Path -LiteralPath $startLink) -and !(Test-Path -LiteralPath $restoreLink)) '取消桌面快捷方式后只保留设置中心入口'
    Invoke-QiGeUninstall 'uninstall'
    Assert-QiGe ($null -eq (Get-Item -LiteralPath $runKey).GetValue($runName)) '卸载移除自身模拟启动项'
    Assert-QiGeFixtures $false
    Remove-QiGeFixtures
    Assert-QiGe (!(Test-Path -LiteralPath $dir)) '保留模式测试完成后已清理模拟数据'

    Invoke-QiGeSetup 1 -log 'install-purge'
    New-QiGeFixtures
    [IO.File]::WriteAllText($marker,$token)
    try{
        Invoke-QiGeUninstall 'uninstall-blocked' -purge -blocked
        Assert-QiGeFixtures $false
    }finally{
        # This marker is a synthetic fixture inside the private test directory only.
        if([IO.File]::Exists($marker) -and [IO.File]::ReadAllText($marker) -ceq $token){Remove-Item -LiteralPath $marker}
    }
    Invoke-QiGeUninstall 'uninstall-purge' -purge
    Assert-QiGeFixtures $true
}finally{
    try{
        if((Test-Path -LiteralPath $uninstall) -and (Test-Path -LiteralPath $reg)){Invoke-QiGeUninstall 'uninstall-cleanup'}
    }finally{
        Remove-QiGeFixtures
        if(Test-Path -LiteralPath $runKey){
            $value=(Get-Item -LiteralPath $runKey).GetValue($runName)
            if($value -and $value -in @($before,$after)){Remove-ItemProperty -LiteralPath $runKey -Name $runName}
            $key=Get-Item -LiteralPath $runKey
            if(!$key.ValueCount -and !$key.SubKeyCount){Remove-Item -LiteralPath $runKey}
        }
    }
}
Assert-QiGe (!(Test-Path -LiteralPath $dir)) '隔离测试目录和模拟数据已清理'
