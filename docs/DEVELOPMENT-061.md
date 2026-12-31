# 栖格桌面 0.6.8 开发交接

> [游戏启动链接解析](../src/GameShortcut.cs)只接受明确的启动命令。[Steam 安装检查](../src/SteamInstall.cs)在每次扫描内共用库清单，确认回收前重读。使用 `--verify` 检查模拟库、失效链接及扫描界面。手动验收时用同一游戏安装、卸载和重装后的链接作对照，确认未安装时仍可选择用 Steam 打开。

[项目首页](../README.md) · [使用说明](USAGE-060.md) · [验证与测速](VERIFY-060.md) · [Wallpaper Engine 实机验证](WALLPAPER-061.md)

本版从 `build-virtual.ps1 -Installed` 生成，沿用 0.6.5 的 `QiGeIconView65.dll` 和三个任务栏原生组件。发布附件保留实机覆盖升级验证过的安装包。主程序的文件版本为 `0.6.8.0`，产品版本中的 `+cf597d6…` 是提交本轮改动前的 Git 基点。复现本版请取发布标签的源码。

## 单击与托盘底色

- [TileWindow.FocusSelection](../src/TileWindow.cs) 在需要时激活格子，保留 Delete、F2 所需的键盘焦点。鼠标捕获前先核对整个窗口组，捕获、编辑或菜单操作期间暂停重排。核对相邻窗口时忽略本进程不可见的辅助窗口和隐藏的输入法窗口。[单击回归](../src/TileActivationChecks.cs) 用两个独立窗口作为边界，另行检查可见窗口的顺序。
- [TrayContrast](../src/TrayContrast.cs) 读取 `TaskbarOptions.TrayBackground`，支持 `auto`、`light`、`dark`、`off`。未配置时读取 Windows 的 `SystemUsesLightTheme`。主屏使用通知区域边界，副屏通过 UI Automation 异步获取时钟位置。没有合适的边界就隐藏底色，不推测图标区宽度。
- [TaskbarStrip](../src/TaskbarStrip.cs) 把半透明底色放在系统任务栏下方，分隔线仍在上方。底色不激活窗口，也不截获指针。全屏避让、系统高对比度和第三方美化冲突时停用。无需读取壁纸像素。

## 格子刷新与模式切换

- [IconRefresh](../src/IconRefresh.cs) 按完整路径区分卡片，保留首尾未变化的区域，重排时复用中间仍存在的项目。改名时重新绑定拖动和文件菜单，跨页清空旧控件。`WrapPanel.Children` 是唯一的显示顺序，空目录或溢出提示位于末尾。新卡片保留固定尺寸和自动化名称，先排版前 24 项。其余卡片进入实际视口、键盘跳转或编辑时再排版。
- [IconViewport](../src/IconViewport.cs) 按布局槽定位可见行，额外预取上下各一行。离开视口释放位图。短暂收起保留已加载内容，持续收起 8 秒后释放位图，没有选中项时释放全部控件。图标大小、小箭头与 DPI 变化通过 `IconOptionsChanged` 更新。
- [IconRequests](../src/IconRequests.cs) 最多同时运行 3 个读取任务，同路径、物理尺寸与箭头选项共用请求。队列和缓存共用一把锁，系统读取在锁外进行。只有最后一个使用者离开且没有显式调用者时才撤销排队任务。已交给 Shell 的调用自然结束，回写前检查控件和缓存是否仍然有效。
- [VirtualIcons](../src/VirtualIcons.cs) 在当前版本获 Explorer 确认前保留原映射。后续修改合并发布，超时后释放并有限重连。纯净模式在后台取完整列表，结果仅在同一模式、同一代请求和同一桌面视图下生效。暂停、退出和切换视图会让旧结果失效。不得创建覆盖桌面的输入层或在恢复时回写系统图标坐标。
- [FolderWatch](../src/FolderWatch.cs) 合并同路径写入通知，按序处理创建、改名和删除。每次最多处理 96 条，普通队列到 2048 条时预留一批改名空间，溢出后补扫。补扫能恢复当前目录内容，无法重建已丢失的每一步改名。拖动、编辑、原生菜单和删除期间延后刷新。
- [MappedContent](../src/MappedContent.cs) 只传递目录、排序方式与手动顺序副本。最多同时读取 4 个目录。无指定顺序时读到第 501 项即停止。有排序条件时遍历整个目录，用最多 501 个候选项的最大堆保留前 500 项和溢出标记。排序键相同时按枚举先后排列。折叠、隐藏或关闭时取消旧读取。系统正在等待网络 I/O 时，取消要等当前枚举调用返回。目录重连或监听溢出后仅清理相应目录的图标缓存。
- [SessionApps](../src/SessionApps.cs) 在一个进程快照中识别同一登录会话的整理和任务栏冲突。启动及显式恢复时重新确认。任务栏单独调节按钮测量频率，全屏和工作区检测继续运行。中文焦点恢复同时最多一个工作线程。
- [RetryDelay](../src/RetryDelay.cs) 按 1、2、4、8、16、30 秒退避，成功后复位。布局文件暂时被锁时保留原内容。读取到损坏的主布局后必须先验证备份，再重建主文件。开始菜单、系统快捷键和文件位置没有新增迁移步骤。

## 桌面图标与中文输入

[桌面显示组件](../native/virtual/icon-display.cpp) 在桌面视图线程内处理来自图标列表的显示通知。系统提供图标状态后，仅移除与系统快捷方式索引匹配的叠加标记。关闭开关、会话结束或视图销毁时撤销显示回调。不能修改共享图像列表，也不要设置系统 Shell Icons 注册表值。

[桌面事件](../src/DesktopLayerEvents.cs) 只向已连接的桌面视图发送短时提示。组件确认桌面位于前台、列表持有输入焦点、没有选择、编辑、鼠标捕获或按键拖动后，再清除单项残留的焦点位。不要清空选择或回写坐标。

[中文输入焦点恢复](../src/DesktopInputFocus.cs) 复用轮询和桌面事件，记录窗口与控件句柄、线程、进程、键盘布局和时间。返回原窗口后等待 170 毫秒，若仍无焦点且身份、布局和交互条件均满足，独立工作线程短暂关联原线程，恢复焦点后立即解除关联。应用切换、布局变化、已有焦点、菜单、拖动及禁用选项等情况下跳过。未采样到原控件、超过两分钟或应用内部的输入法状态异常时，无法保证恢复。程序不读取输入内容，不切换输入法。

## 语言栏与任务栏分隔线

打开输入法列表时，面板 `Shell_InputSwitchTopLevelWindow` 在动画期间会短暂经过主屏任务栏中心。随后资源管理器的 `Shell_InputSwitchDismissOverlay` 透明窗口接收点击空白处关闭面板的操作。旧版本通过任务栏中心点判断遮挡，此时双屏都会命中该窗口。

[TaskbarSession.cs](../src/TaskbarSession.cs) 同时核对窗口类和桌面 Explorer 的进程 ID。[TaskbarStrip.cs](../src/TaskbarStrip.cs) 在命中该层时继续绘制。[TaskbarCoverage.cs](../src/TaskbarCoverage.cs) 与 [TaskbarScene.cs](../src/TaskbarScene.cs) 使用相同条件，避免将跨屏透明窗口认作全屏应用。保留已有分隔线的点击穿透和层级，不改变输入法窗口。

复测时在双屏启用上下白线，点语言栏按钮并保持面板打开至少两秒。检查两块屏幕的白线，再切换并切回原输入法。另测关闭面板、应用最大化和全屏避让。

## Win + D 实机回归

显示桌面时，Explorer 可以把桌面宿主抬到格子前面，窗口的可见标志和坐标仍然正常。[DesktopLayerEvents.cs](../src/DesktopLayerEvents.cs) 只订阅桌面宿主线程的前台变化和顶层窗口重排通知，合并后由 UI 线程调用 `Layer()`。格子和背景使用不激活窗口的方式排列在桌面上方。保留 750 毫秒轮询以处理通知丢失和宿主更换。

在运行安装版时，打开一个普通窗口作为前台，保持键鼠空闲。运行 [show-desktop.ps1](../tests/show-desktop.ps1) 时，省略 `-Toggle` 只读取状态。加上该参数会成对发送 Win + D，检查每个标题栏中心实际命中的窗口，并检查原前台窗口是否恢复。

~~~powershell
.\tests\show-desktop.ps1 -Toggle -Rounds 3
# 手动开启纯净壁纸模式后执行。完成后关闭纯净模式，再复测正常整理。
.\tests\show-desktop.ps1 -Toggle -Pure
~~~

`DesktopMs` 记录从发送快捷键到桌面成为前台的时间。`StableMs` 从桌面成为前台起算，记录最后一次失去命中后恢复稳定的首个采样时间。纯净模式预期可见格子数为零。脚本不切换整理模式，也不判断 Wallpaper Engine 的内容响应。

## 从 0.5.19 接手

| 变化 | 开发时应保留的行为 |
| --- | --- |
| 0.6.0 新增桌面右键和纯净壁纸 | 退出后仍可从右键启动。纯净模式暂时隐藏全部图标和格子，退出模式时恢复此前的整理状态。普通临时隐藏则让 Windows 显示原生图标。 |
| 0.6.0 新增多屏布局记忆 | 按显示器组合、位置、分辨率和缩放保留最近 12 套格子位置与尺寸。分组、文件顺序和标签页共用。 |
| 0.6.0 新增格子标签页与外观选项 | 普通格可分 12 页、跨页拖动和分别排序。只有一页时隐藏页签栏。映射格仍显示真实目录。标题字号和边框强度可按格调整。 |
| 0.6.0 优化图标与刷新 | 加载可见行及上下各一行的图像，收起约 8 秒后释放闲置资源，保留选择状态。目录监听出错时重建监听，可在桌面概览手动同步。 |
| 0.6.2 失效快捷方式 | 双击与手动扫描共用检测逻辑。Steam 游戏库只在同一轮检查中复用，回收前重新读取。 |
| 0.6.1 缩短响应时间 | 已运行时先发送单实例事件。首次启动并行加载布局与初始化界面，尽早提交桌面分组。纯净模式只取路径，设置中心直接打开目标页并复用导航。 |

## 在新电脑上构建

建议在 Windows 11 x64 已登录的交互会话中使用 PowerShell 7、Git 和 .NET 10 SDK。程序目标为 x64 的 .NET Framework 4.8，使用 WPF。下面复用已发布的原生组件，首次构建还需访问 NuGet，打包脚本会下载并校验 Inno Setup 6.7.3 和简体中文语言文件。仅在重编原生组件或编译右键测试工具时需要 MinGW-w64。

### 1. 准备源码与运行文件

检出 `v0.6.8` 或解压同版源码，进入含 `build-virtual.ps1` 的目录。下列各段在同一个 PowerShell 窗口中运行。便携包用于提供构建所需的原生组件和许可文件。

~~~powershell
if (!(Test-Path -LiteralPath '.\src\TileActivationChecks.cs')) { throw '缺少 0.6.8 的图标单击检查源码。' }
~~~

`-Sdk` 指向含 `dotnet.exe` 的目录。`-Runtime` 指向已解压、直接含四个原生 DLL 的应用目录。下面先校验发布包再定位该目录。已自行下载时也可在核对 SHA-256 后手动指定这两个变量。

~~~powershell
$ErrorActionPreference = 'Stop'
$sdk = Split-Path -Parent (Get-Command dotnet.exe).Source
& "$sdk\dotnet.exe" --list-sdks
$base = 'https://github.com/ruoyuguize/QiGeDesktop/releases/download/v0.6.8'
$name = 'QiGeDesktop-0.6.8-win-x64.zip'
$cache = Join-Path $PWD ('.build\runtime-068-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($cache)
$zip = Join-Path $cache $name
$sums = Join-Path $cache 'SHA256SUMS.txt'
Invoke-WebRequest "$base/SHA256SUMS.txt" -OutFile $sums
Invoke-WebRequest "$base/$name" -OutFile $zip
$pattern = '^([A-Fa-f0-9]{64})\s+\*?' + [regex]::Escape($name) + '$'
$entry = @(Select-String -LiteralPath $sums -Pattern $pattern)
if ($entry.Count -ne 1 -or (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $entry[0].Matches[0].Groups[1].Value) {
    throw '便携包与发布页校验文件不一致，请核对版本和下载内容。'
}
Expand-Archive -LiteralPath $zip -DestinationPath "$cache\payload"
$dll = @(Get-ChildItem -LiteralPath "$cache\payload" -File -Recurse -Filter QiGeIconView65.dll)
if ($dll.Count -ne 1) { throw '请确认已完整解压 0.6.8 x64 便携版。' }
$runtime = $dll[0].DirectoryName
~~~

保留该目录的许可及说明文件。`build-virtual.ps1` 会复制 `ExplorerTAP.dll`、`QiGeTrayPosition.dll`、`QiGeAppearance.dll` 和配套声明，`-UseReleaseComponent` 另行校验并复制 `QiGeIconView65.dll`。主程序与托管依赖由项目重新构建。

### 2. 先跑隔离检查

~~~powershell
.\build-virtual.ps1 -Sdk $sdk -Runtime $runtime -Installed -UseReleaseComponent -Checks
$checkExe = Join-Path $PWD '.build\virtual068\checks\栖格桌面.exe'
$out = Join-Path $PWD ('.build\verify-068-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$p = Start-Process -FilePath $checkExe -ArgumentList @('--verify', ('"' + $out + '"')) -WindowStyle Hidden -Wait -PassThru
$log = Join-Path $out 'verification.txt'
Get-Content -LiteralPath $log -Tail 6
if ($p.ExitCode -ne 0 -or !(Select-String -LiteralPath $log -Pattern '^failures=0$')) {
    Select-String -LiteralPath $log -Pattern '^FAIL |Exception'
    throw '应用检查失败，请查看完整记录。'
}
~~~

检查程序依靠 `--verify` 进入独立配置和样本目录，测试中会创建 WPF 窗口。直接双击带 `-Installed -Checks` 的程序仍可能进入正式配置。检查目录和截图均留在 `.build`，不要用它们制作发布包。

### 3. 构建正式版和安装包

~~~powershell
.\build-virtual.ps1 -Sdk $sdk -Runtime $runtime -Installed -UseReleaseComponent
.\installer\compile.ps1 -VirtualInstalled
.\tests\installer.ps1 -VirtualInstalled
$app = Join-Path $PWD '.build\virtual068\app'
(Get-Item -LiteralPath "$app\栖格桌面.exe").VersionInfo.FileVersion
Get-FileHash -LiteralPath '.\dist\栖格桌面-0.6.8-安装程序-x64.exe' -Algorithm SHA256
~~~

主程序文件版本应为 `0.6.8.0`。便携版取 `$app` 中的全套文件。安装包和对应的 `.sha256` 位于 `dist`。安装测试使用单独的产品标识、模拟桌面和菜单注册项，会在当前账户下临时创建测试开始菜单入口。安装包重新编译后的摘要可能与发布包不同。

### 4. 修改原生代码时

只改 [桌面显示组件](../native/virtual/icon-display.cpp) 时，沿用 `-Runtime $runtime` 并去掉 `-UseReleaseComponent`，让脚本调用 x64 `g++.exe`。若同时修改任务栏组件，准备同一工具目录下的 `g++.exe` 和 `dlltool.exe`，执行以下步骤。

~~~powershell
.\build.ps1 -Sdk $sdk
$runtime = Join-Path $PWD '.build\compact\栖格桌面'
.\build-virtual.ps1 -Sdk $sdk -Runtime $runtime -Installed -Checks
~~~

使用第 2 步的 `--verify` 命令验证新组件，然后重复第 3 步，保持去掉 `-UseReleaseComponent`。`build.ps1` 单独生成的默认程序使用 0.5.15 的旧收纳逻辑，此处只使用它生成的公共组件和说明。任务栏构建从固定上游包提取 `ExplorerTAP.dll`，其来源和离线缓存方式见 [TTB-052.md](TTB-052.md) 与 [原生构建脚本](../native/ttb/build.ps1)。

## 配置、升级与回退

| 运行方式 | 配置目录与影响 |
| --- | --- |
| 安装版、发布便携版、`-Installed` 正常启动 | 共用 `%USERPROFILE%\.QiGeDesktop`。只有安装程序会注册当前用户的桌面右键命令和开始菜单入口。 |
| 省略 `-Installed` 的虚拟预览版 | 输出在 `dist\0.6.8-virtual\栖格桌面`。沿用 `%USERPROFILE%\.QiGeDesktop-Preview-060`，首次建档优先读取 `.QiGeDesktop-Preview-0517`，无旧预览布局时从正式配置导入或新建。 |
| `-Checks` 并指定 `--verify` | 使用本次测试的独立目录。测试报告由 `verification.txt` 和截图组成。 |

预览版与正式版共享真实文件和系统桌面，配置隔离只保护偏好。切换程序前先退出当前实例。开发机切换回旧版前先备份整个正式配置目录、桌面和旧收纳目录中的原件。旧版重写布局时可能丢弃新的标签页和外观字段。回退时退出栖格，使用对应版本的程序和升级前配置快照。

`layout.json` 记录格子与路径，`screen-layouts.json` 保存屏幕组合，`before-sort.json` 用于撤销整理。`taskbar.json`、`audio.json` 分别保存任务栏与音频偏好。`desktop-return.json` 供旧收纳版本核对归还记录，遇到旧路径问题时保留。换机前另行复制原件，复核映射目录和音频设备。不要将用户配置、恢复记录、显示器标识、截图或诊断日志加入仓库和发布包。

## 代码入口与需要保持的约束

| 模块 | 调试入口 |
| --- | --- |
| 启动与右键 | [Program.cs](../src/Program.cs) 的 `Main` 先尝试通知已有实例，`Run` 处理首次启动和特殊命令。[DesktopModes.cs](../src/DesktopModes.cs) 把事件切回 UI 线程。安装程序在 `HKCU\Software\Classes\DesktopBackground\shell` 写入 `QiGe.Desktop` 与 `QiGe.Desktop.Wallpaper` 两条直接命令，分别传 `--toggle-organize`、`--clean`。开始菜单传 `--settings`。 |
| 桌面与壁纸 | [VirtualIcons.cs](../src/VirtualIcons.cs) 将待收纳路径发布给 [QiGeIconView65](../native/virtual/icon-display.cpp)。原生组件在 Explorer 的桌面视图临时移除和归还项目，并监测客户端存活。文件保留原位置。纯净模式通过 [DesktopSnapshot.ReadPaths](../src/DesktopSnapshot.cs) 收集可见项，退出时撤销本次隐藏。格子保持独立小窗口，避免在格外铺设接收输入的窗口。 |
| 标签页与图标 | [TileTabs.cs](../src/TileTabs.cs) 通过 `Membership` 将页号与 `Tile.Paths` 按索引关联。拖放、去重、删除和排序须同步维护两者。视图只加载当前页，桌面过滤覆盖所有页。[TileTabsView.cs](../src/TileTabsView.cs) 提供页签交互，[IconViewport.cs](../src/IconViewport.cs) 管理可视范围。调整排序时也要核对图像和卡片顺序。 |
| 屏幕与任务栏 | [ScreenLayouts.cs](../src/ScreenLayouts.cs) 等屏幕变化稳定约 1.5 秒后再应用布局，[WorkArea.cs](../src/WorkArea.cs) 处理任务栏和可用工作区。[TaskbarSession.cs](../src/TaskbarSession.cs) 管理原生外观和位置保护。任务栏依赖 `ExplorerTAP.dll`、`QiGeAppearance.dll` 和 `QiGeTrayPosition.dll`，无需单独启动 TranslucentTB。 |
| 文件和卸载 | [VirtualDesktop.cs](../src/VirtualDesktop.cs) 处理虚拟拖放，[DesktopStorage.cs](../src/DesktopStorage.cs) 兼容历史原件。[UninstallCommand.cs](../src/UninstallCommand.cs) 与 [UninstallRestore.cs](../src/UninstallRestore.cs) 负责卸载前的检查和旧原件归还。普通退出不执行卸载搬移。 |

## 验收与排障

使用第 2 步的 `--verify`、第 3 步的 `tests/installer.ps1 -VirtualInstalled` 和下方只读诊断。安装版正在运行时，可在正常整理状态使用 `.\tests\verify.ps1`。进入纯净模式后改用 `.\tests\verify.ps1 -Pure`。两个命令均不会切换模式。请使用当前源码中的脚本，早期脚本会将已分组项目误报为缺失。

- **发布目录报错**　[安装编译脚本](../installer/compile.ps1) 检查文件清单、版本和原生组件摘要。请从干净的源码目录重建同一批产物，避免混入其他版本的 DLL 和测试输出。修改原生组件后重新生成主程序以更新内置摘要。
- **右键没有入口**　检查是否运行了安装程序。Windows 11 可先打开“显示更多选项”。按[菜单验证步骤](VERIFY-060.md)执行 `--list`，确认两条命令都指向当前安装路径。便携版单独运行不会重新注册旧的命令。
- **桌面图标不符合预期**　先确认 Windows 已启用“显示桌面图标”，检查腾讯桌面整理等冲突，再到桌面概览点击“重新同步”。安装版运行时应看到 `Menu = True`。正常整理稳定后应检查 `Virtual region=0`、`detached` 与 `grouped` 数值相等，`residual` 和 `missingLoose` 为零。此时 `Missing` 会计入已收纳的桌面文件系统项。纯净模式下应查看 `Shell = 0`、可见格子数为零以及退出后的恢复情况，额外隐藏的未分组项会计入 `missingLoose`。
- **性能和壁纸**　按[验证与测速](VERIFY-060.md)分别记录启动、纯净模式及设置首开时间。双屏命中检查不能证明实际壁纸响应。按[实机清单](WALLPAPER-061.md)复核并记录 Wallpaper Engine 版本、壁纸和显示器组合，另行验证物理插拔。

在已登录的交互会话中，可用刚构建的正式版读取同一账户的桌面状态。以下命令不启动整理。报告仅用于本机排障。

~~~powershell
$probe = Join-Path $PWD '.build\virtual068\desktop-state.txt'
[void][IO.Directory]::CreateDirectory((Split-Path -Parent $probe))
$p = Start-Process -FilePath "$app\栖格桌面.exe" -ArgumentList @('--probe-readonly', ('"' + $probe + '"')) -WindowStyle Hidden -Wait -PassThru
if ($p.ExitCode -ne 0) { throw '读取失败，请检查报告旁的 .error.txt 文件。' }
Get-Content -LiteralPath $probe
~~~
