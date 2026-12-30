# 栖格桌面开发说明

**从 0.6.2 开始开发**　请先看[当前版本开发交接](DEVELOPMENT-061.md)，其中包括新电脑构建、组件来源、配置隔离和验收步骤。下文保留早期版本的实现背景。

[返回项目首页](../README.md) · [新电脑接手](HANDOFF.md) · [使用说明](USAGE.md) · [测试与验收](TESTING.md)

0.5.19 使用安装版虚拟收纳构建，参见[构建入口](HANDOFF.md#复现-0519)和[卸载行为](USAGE-0519.md#卸载)。`UninstallCommand.cs` 负责卸载前的状态检查，`UninstallRestore.cs` 负责旧原件归还。

下文的旧收纳流程对应 0.5.15 源码。安装版和便携版使用相同的当前账户配置，早期预览版目录保留独立。运行主程序会读取真实布局和任务栏偏好。文件操作先在临时样本上验证。Wallpaper Engine 实机结果按[对照步骤](HOME-TEST.md)单独记录。

## 音频切换

- [AudioSettings.cs](../src/AudioSettings.cs) 和 [AudioKeyEditor.cs](../src/AudioKeyEditor.cs) 负责方案增删、设备选择与快捷键录入。仅在编辑窗口激活时接收栖格已有的快捷键消息，避免录入时触发操作。
- [AudioShortcut.cs](../src/AudioShortcut.cs) 检查冲突并管理全局注册。换键时先申请新组合，保存成功后释放旧组合。Windows 的全局注册检查不能覆盖其他应用内部的快捷键。
- [AudioRouting.cs](../src/AudioRouting.cs) 读取本机 `audio.json`，迁移时保留用户配置过的第四组。[AudioController.cs](../src/AudioController.cs) 串行处理请求，[WindowsAudio.cs](../src/WindowsAudio.cs) 枚举活动端点。设置默认端点依赖未公开的 IPolicyConfig 接口，系统更新后应复测。切换后检查系统、多媒体和通信角色，失败时尝试逐项恢复。
- [AudioChecks.cs](../src/AudioChecks.cs) 使用模拟设备与隔离配置。音频端点标识和个人设备名称不应随程序或源代码分发。

## 任务栏组件

| 入口 | 负责的工作 |
| --- | --- |
| [TaskbarSettings.cs](../src/TaskbarSettings.cs) 和 [TaskbarRules.cs](../src/TaskbarRules.cs) | 设置页、场景预览、滑块和窗口规则 |
| [TaskbarOptions.cs](../src/TaskbarOptions.cs) 和 [TaskbarScene.cs](../src/TaskbarScene.cs) | 读写独立的 `taskbar.json`，根据前台状态、显示器、窗口例外和节能状态选择场景 |
| [TaskbarSession.cs](../src/TaskbarSession.cs) 和 [TaskbarEngine.cs](../src/TaskbarEngine.cs) | 跟踪每块屏幕的任务栏，应用外观、处理重试和还原。原生外观服务使用独立 STA |
| [TaskbarIcons.cs](../src/TaskbarIcons.cs)、[TaskbarBand.cs](../src/TaskbarBand.cs) 和 [TaskbarStrip.cs](../src/TaskbarStrip.cs) | 从 UI Automation 读取按钮组，计算线长和间距，在局部可穿透窗口渲染白线 |
| [TaskbarPosition.cs](../src/TaskbarPosition.cs)、[TaskbarHeight.cs](../src/TaskbarHeight.cs) 和 [WorkArea.cs](../src/WorkArea.cs) | 检测可用系统档位，核对切换结果，按屏幕工作区调整格子 |
| [TaskbarCoverage.cs](../src/TaskbarCoverage.cs) 和 [TaskbarLift.cs](../src/TaskbarLift.cs) | 最大化、全高贴靠和全屏避让，任务栏整排上移与恢复 |
| [TaskbarLiftEvents.cs](../src/TaskbarLiftEvents.cs) | 根据位置通知执行普通校正 |
| [TaskbarLayoutGuard.cs](../src/TaskbarLayoutGuard.cs) 和 [qige-tray-position.cpp](../native/ttb/qige-tray-position.cpp) | 实验性移动前位置保护，启用前核对内置组件摘要 |

### 来源、构建与许可

[原生组件脚本](../native/ttb/build.ps1)从仓库内锁定的 TranslucentTB 2026.4 源码中提取 XAML 外观分支和接口约定，编译 `qige-appearance.cpp` 得到 `QiGeAppearance.dll`。官方 x64 发布包只提取 `ExplorerTAP.dll`，按固定 SHA-256 验证下载包和 DLL。运行栖格无需再下载组件或启动 TranslucentTB.exe。检测到独立版时暂停背景接管，保留分隔线管理。升级上游时同时核对外观服务版本、接口、许可与通知文件，以及两屏实际透明度和退出后的背景恢复。来源、版本、GPLv3 许可及重建上游组件的方法见[任务栏组件说明](TTB-052.md)。

`QiGeTrayPosition.dll` 是栖格单独构建的位置组件。发布脚本把同批 DLL 的 SHA-256 写入主程序集的 `QiGeLayoutHash` 元数据。只构建 C# 项目或单独替换 DLL 会影响校验，实验保护不可用时由普通校正继续处理。离线准备时可将 `QIGE_TTB_ARCHIVE` 指向已校验的上游原始便携 ZIP，另行缓存 NuGet 依赖、Inno Setup 包和简体中文语言文件。

### 场景、渲染和上移

- 默认场景始终有效，其他 6 个场景可单独启用。窗口规则按进程名、标题或窗口类名匹配，引用已有样式。栖格和常见 Wallpaper Engine 进程在忽略列表中。任务栏配置不随格子布局导入。旧单线开关迁移到两条独立白线，旧 `LineGap=5` 在未手工设置时对应上间距 2、下间距 5。显式零值保留。
- 控制器约每 90 ms 核对前台和原生任务栏位置。在没有变化时约每 630 ms 重新检查场景与按钮组。滑块输入通过 `PreviewLines()` 使用最近一次有效按钮边界，在下一次渲染时预览，停止输入约 150 ms 后保存。UIA 读取放在后台，失败时隐藏白线。窗口按钮组边界不含时钟和托盘。
- 上移量按显示器 DPI 换算。只移动底部原生任务栏外框，保持选中背景、图标、时钟、通知区和点击区域的相对位置。上移不会改写系统工作区。工作区变化时，格子应避开实际任务栏边界，同时保留原显示器的布局参考。系统任务栏位置和高度单独应用，退出后保留。
- 普通窗口与最大化、全高贴靠、无边框全屏的判断按屏幕独立进行。受影响屏幕临时贴底，最大化时双线收进任务栏，全屏时隐藏。其他屏幕应维持原状态。退出相应状态后恢复场景上移量。此行为独立于“窗口最大化”外观场景开关。

### 两种复位处理与回退

1. 普通校正默认开启。任务栏获得焦点、右键菜单关闭后失去焦点都可能触发贴底。判定条件检查窗口归属、内容边界和原停靠位置。不能只按前台窗口过滤。关闭“防止空白处跳动”后仅作定时核对。
2. “阻止任务栏复位”默认关闭，依赖普通校正开关。启用时，栖格在首次上移之前为已识别的原生任务栏准备保护。Explorer 中的布局组件只对窗口、屏幕、尺寸、内容边界及上移量都符合条件的贴底请求保持原纵坐标。其他交互沿用 Windows。关闭、主动贴底和退出时撤销保护。栖格失联约 3.2 秒后实验保护失效。此超时与普通位置校正是两套独立机制。
3. 资源管理器版本会影响稳定性。检测到 Explorer 进程变化时，本次会话退回普通校正。重新开关实验选项可重试。任务栏已经上移时重新开启保护，可能需要下一次上移才接管。检查状态显示“已启用位置保护”。若显示等待，可把滑块调低 1 px 再调回。
4. 为保证异常退出时待处理的窗口回调仍能安全返回，Explorer 可能保留已加载的位置组件直到其进程退出。打包请使用未被运行实例占用的干净目录。若安装提示文件占用，先保存工作、退出栖格，注销 Windows 后重新登录。0.5.15 移除了独立还原进程。正常退出恢复偏移和外观，强退时偏移记录由下次启动处理。

## 在 Windows 上构建

构建环境为 Windows 11 x64、PowerShell 7、.NET 10 x64 SDK 和 x64 MinGW-w64。确保 PATH 可找到同一工具链的 g++.exe 和 dlltool.exe。默认编译目标为 `net48`，安装版和精简便携版均使用系统自带的 .NET Framework 4.8 或更高版本。最终用户无需安装 .NET 10。运行界面测试需要已登录的交互式桌面和 Windows 资源管理器。

首次构建精简版需要联网，从 NuGet 还原 `Microsoft.NETFramework.ReferenceAssemblies.net48`、`System.Text.Json` 及相关依赖。引用程序集只用于编译，运行所需 DLL 随包提供。缓存目录为 `.build/packages/`。

在仓库根目录打开 PowerShell 7。`-Sdk` 接受包含 `dotnet.exe`、`sdk`、`shared` 和 `host` 的安装根目录。先核对 SDK 和运行时版本，再构建。

```powershell
$sdk = Split-Path -Parent (Get-Command dotnet.exe -ErrorAction Stop).Source
dotnet --version
dotnet --list-runtimes
Get-Command g++.exe,dlltool.exe
g++.exe -dumpmachine
.\build.ps1 -Sdk $sdk -CompileOnly
.\build.ps1 -Sdk $sdk -Zip -Installer
# 安装并启动同一版本，再执行只读核对
.\tests\verify.ps1
```

| 操作 | 产物与用途 |
| --- | --- |
| `-CompileOnly` | 先编译原生组件，再编译 Release，输出到 `src/bin/Release/`。不执行发布与打包。 |
| 不加参数 | 发布精简版至 `.build/compact/栖格桌面/`。 |
| `-Installer` | 生成 `dist/栖格桌面-0.5.15-安装程序-x64.exe` 和 SHA-256 校验文件。仅支持精简版。 |
| `-Zip` | 在仓库根目录生成精简便携包 `栖格桌面-0.5.15-win-x64.zip` 并输出 SHA-256。 |
| `-FullRuntime -Stage -Zip` | 仅在需要自带 .NET 10 运行库的便携版时使用。发布至 `.build/stage/栖格桌面/`，在仓库根目录生成 `栖格桌面-0.5.15-win-x64-dotnet10.zip`。 |

**发布前使用干净的暂存目录。** 脚本不会清除上次构建留下的文件。精简版应保留主程序、主程序的 `.exe.config`、依赖 DLL、第三方声明和使用说明。安装包编译脚本会拒绝混有旧版 `runtime/` 或 .NET 10 主程序文件的目录。

备用便携包的目标是 `net10.0-windows` 和 `win-x64`。脚本从 SDK 目录选择稳定版 10.0.x 的 `host/fxr`、`Microsoft.NETCore.App` 和 `Microsoft.WindowsDesktop.App`，放入 `runtime/`。使用 `-FullRuntime` 时建议同时使用 `-Stage`，否则将写到根目录的 `栖格桌面/`，可能与正在运行的程序冲突。`-SkipRuntime` 只适合已有完整运行库的本地增量调试。

用户文档维护在 [USAGE.md](USAGE.md)。构建脚本将它复制为便携包内的 `使用说明.txt`。更新版本时同步检查项目文件、应用清单、设置页、验证日志标题、压缩包文件名和文档版本。

## Windows 安装包

[构建脚本](../installer/compile.ps1)首次运行时下载 [Inno Setup 编译工具 6.7.3](https://www.nuget.org/packages/Tools.InnoSetup/6.7.3) 和[同版本简体中文翻译](https://github.com/jrsoftware/issrc/blob/is-6_7_3/Files/Languages/Unofficial/ChineseSimplified.isl)。两个文件按固定 SHA-256 校验，缓存在 `.build/` 中。安装过程不依赖网络。

[安装脚本](../installer/QiGe.iss)采用当前用户安装，使用固定的 AppId `QiGeDesktop`。新安装时可选择安装目录和是否创建桌面快捷方式。开始菜单入口带 `--settings`。安装程序检测 .NET Framework 4.8 或更高版本。0.4.20 精简版可直接在原目录覆盖更新至 0.5.15，保留布局、分组和设置。已安装 0.4.1 完整版的用户需先卸载旧版，再安装精简版，避免混用两种运行库。

确认安装或卸载时，通过退出事件请求正在运行的实例保存布局并退出。安装只迁移原先启用的栖格启动项。卸载前即使主实例已退出，也要检查 `restore-icons.pending`。标记仍在时中止卸载，保留恢复所需的程序和数据。详见[调试与恢复](#调试与恢复)。

交互卸载时，“同时删除本机布局和设置”默认不勾选。用户选择后点“下一步”，再确认卸载。静默卸载默认保留数据，只有显式传入 `/PURGEDATA=1` 才会清理。清理时须同时处理 `%USERPROFILE%\.QiGeDesktop` 和 `%LOCALAPPDATA%\QiGeDesktop`，否则 `Store.Migrate` 可能在下次启动时重新导入旧布局。

清理范围限于栖格生成的布局与设置、自动备份、整理快照和日志。只处理已知文件，保留其他文件，不沿布局中的路径删除原件。注意保护 `%USERPROFILE%\栖格收纳` 和旧版 `%USERPROFILE%\栖格文件`，也要保留用户另行导出的 JSON。验证步骤见[测试说明](TESTING.md)，安装流程回归脚本见 [tests/installer.ps1](../tests/installer.ps1)。

## 构建后验收

- 运行 `.\tests\installer.ps1` 检查独立安装测试。它使用 `QiGeDesktop.InstallerTest`、模拟桌面和临时目录，并会短暂建立测试专用的开始菜单快捷方式及注册表项。在已登录的 Windows 会话中执行。
- 已安装并运行发布版时，使用 `.\tests\verify.ps1`。运行本地构建时传入 `-AppDir '.\.build\compact\栖格桌面'`。确认窗口宿主、Shell 图标与菜单，再进行实际文件拖放和复制粘贴测试。
- 真实任务栏测试的 `-Apply` 参数会变更 Windows 任务栏位置和高度，可能重排窗口及桌面图标。先用只读模式。观察菜单打开和点桌面取消时的图标变化，独立记录屏幕像素和窗口坐标。完整命令、临时窗口隔离测试及双屏通过条件见[测试清单](TESTING.md)。
- 随发布文件保留应用代码、构建脚本、上游源码获取方式与第三方许可。分别校验安装版、便携版和对应源码。不要把本机原件、配置、绝对路径、日志及包缓存写入仓库。

## 从哪段代码开始

| 开发任务 | 源文件与入口 |
| --- | --- |
| 启动、单实例、暂停与退出 | [Program.cs](../src/Program.cs) 中的 `Program.Main`、`Manager` 和 `IconLease` |
| 两套运行环境共用的路径、通配符与文件枚举 | [Platform.cs](../src/Platform.cs) 中的 `Platform`，注意递归查找时跳过重解析点 |
| 布局、分类、图标缓存与文件引用 | [Model.cs](../src/Model.cs) 和 [TileFiles.cs](../src/TileFiles.cs) |
| 格子窗口、收起、拖动与对齐 | [TileWindow.cs](../src/TileWindow.cs) 和 [TileAlignment.cs](../src/TileAlignment.cs) |
| 桌面原件的移入、取出和回滚 | [DesktopStorage.cs](../src/DesktopStorage.cs) 与 [DesktopStorageChecks.cs](../src/DesktopStorageChecks.cs) |
| 读取 Shell、拖回桌面时请求定位 | [DesktopSnapshot.cs](../src/DesktopSnapshot.cs) 和 [NativeDropPosition.cs](../src/NativeDropPosition.cs) |
| 复制、剪切和完整名称 | [FileClipboard.cs](../src/FileClipboard.cs)、[TileSelection.cs](../src/TileSelection.cs) 和 [IconLabel.cs](../src/IconLabel.cs) |
| 设置界面和通用控件 | [Settings.cs](../src/Settings.cs) 和 [UI.cs](../src/UI.cs) |
| 原生文件菜单和快捷方式图标 | [ShellMenu.cs](../src/ShellMenu.cs) 和 [ShortcutIcons.cs](../src/ShortcutIcons.cs) |
| 设置中心背景和实机检查 | [Glass.cs](../src/Glass.cs)、[CompositionGlass.cs](../src/CompositionGlass.cs) 和 [verify.ps1](../tests/verify.ps1) |

### 原生桌面和格内操作

- `ShellMenu.cs` 对单项菜单请求重命名能力。F2、再次点击文字和 Windows 菜单共用 `TileItemEditor.cs`。`ItemRename.cs` 核对原件身份、处理扩展名与命名冲突、更新普通引用和映射格顺序，保存失败时尝试回滚。

- 启动时只构建格子与相关效果窗口。格外由 Explorer 接收鼠标、键盘、拖放和菜单操作。栖格不裁剪或隐藏系统列表，不为未入格项目创建窗口，不接管系统排序。“跟随桌面”只读取图标尺寸。
- 从格子拖回桌面时，`NativeDropPosition.Schedule` 仅为本次实际取出的原件请求一次位置。后台 STA 等待 Shell 枚举新项目，检查文件身份和空位，跳过已开自动排列或已隐藏系统图标的情形。失败时沿用 Windows 的位置，无需刷新整个桌面。
- 格内复制和剪切统一走 `FileClipboard`。键盘入口识别 Ctrl+C、Ctrl+Insert 和 Ctrl+X。右键入口匹配 Shell 规范命令 `copy`、`cut`。剪贴板写入 Unicode 文件列表 `CF_HDROP` 和 `Preferred DropEffect`。使用选中项的实际路径，保留快捷方式本身。后续粘贴由目标程序处理。
- `IconLabel` 的常规卡片保留两行。鼠标完成单选后，`RevealIconName` 检查是否省略，优先在当前格内用不响应命中的画布显示全名。容不下时使用局部、无激活、鼠标穿透的弹出窗口。滚动、失焦、打开菜单、拖动或清空选择时关闭。不要改动卡片宽高、滚动范围和插入位置计算。

### 移入和取出原件

1. 外部拖放入口为 `Manager.DropItems`。`TileFiles.Link` 校验路径与容量，`DesktopStorage` 仅识别个人或公共桌面的直接子项。拖放协议优先返回 Link，其次 Copy，移动由栖格处理，避免源程序二次删除。桌面子目录中的文件、其他目录和映射格来源保留原路径引用。两个来源分别共用 `%USERPROFILE%\栖格收纳\个人桌面` 和 `%USERPROFILE%\栖格收纳\公共桌面`，跨格操作不改存储路径。
2. `Batch.Collect` 使用同卷移动，拒绝系统项、重解析点和同名冲突，更新成功移动的路径引用。手动整理先显示公共项目数量，拖入公共桌面项目要确认对其他账户的影响。自动分类只处理新建的个人桌面项目。
3. `Batch.Release` 从存储目录推回来源，检查两个桌面目录的同名项。公共目录写入被拒绝时尝试个人桌面，同样不覆盖。移除普通格子也会取出原件。其他引用只解除分组，移除映射格保留目录。
4. `DesktopStorage.Apply` 记录原有引用与已完成的移动。若移动或保存布局异常，恢复引用并逆序尝试撤回已移动的项目。撤回失败时提示原件所在路径。排障时先核对实物，避免覆盖任一版本。
5. 升级时保留历史虚拟引用。导入或撤销布局时，`Reconcile` 尝试关联原路径或收纳路径，并把快照中缺失的已收纳项目补入“已收纳”组。布局 JSON 不包含文件内容。

### 设置中心与延时

图标尺寸、格子选择、查找范围、快捷键和两项延时使用统一的下拉列表样式。检查窄屏排版时，留意较长的格子名称和说明文字是否遮挡下拉按钮，并确认选中项与展开列表的显示一致。

“壁纸交互”按 `Profile.Normalize` 处理后的实际值显示延时。`OpenMs` 的范围为 0 至 3000 毫秒，0 表示立即展开。`CloseMs` 的范围为 150 至 10000 毫秒。当前值不在预设列表时也应作为选项显示，打开设置页不应改变它。旧版默认值迁移见[布局与版本兼容](#布局与版本兼容)。

### 拖动与外观

文件监视器收到快捷方式改名通知时，`Profile.RenameReference` 忽略原路径后追加 `~RF`、六位十六进制字符和 `.TMP` 的替换副本。真实改名应保留原顺序。`RepairShortcutReferences` 只修复已消失的替换副本，要求原快捷方式存在且没有被分组或排除。此流程只操作布局引用。

`NotifyFolder` 将新建后尚未分类的路径跟随改名更新，忽略临时替换副本。已删除项从待分类集合移除。文件原地保存时只刷新相关的按修改时间排序的格子。

- [DeleteSelection.cs](../src/DeleteSelection.cs) 将选中项的原始路径交给 Windows 文件操作接口。格内通过当前窗口处理 Delete，不注册全局热键。确认前后通过不跟随重解析点的文件句柄读取卷标识、文件编号、创建时间、写入时间、类型和大小。提交文件操作前有一项不符就中止整批。回收后仅清理确认已消失的引用和手动排除记录。
- [AppShortcuts.cs](../src/AppShortcuts.cs) 单独在 STA 线程读取 Windows 应用列表。已有快捷方式复制原链接，注册应用使用 Shell 项目标识创建快捷方式，避免依赖版本目录。名称冲突时展示各自的目标，已知文件夹路径的展开仅用于显示和检索。自定义名称不改应用标识，也不覆盖现有链接。
- [TileSelection.cs](../src/TileSelection.cs) 中的 `IconCard` 统一绘制悬停和选中背景。格内从空白处开始框选，由当前窗格捕获鼠标，命中范围裁至可见内容。刷新时按路径保留仍存在的选中项。临时隐藏格子时清空选择。窗格失去焦点时收起完整名称。
- [Native.cs](../src/Native.cs) 中的 `DesktopWindow` 在首次显示前为格子与拖动预览设置工具窗口标记。预览窗口还需要鼠标穿透。设置中心保留普通窗口行为。
- [ShellMenu.cs](../src/ShellMenu.cs) 用桌面视图构造多选菜单。包含非桌面项目时，创建临时 Shell 结果视图统一解析不同目录下的原件，关闭菜单后释放。若任何项目解析失败，则不执行操作。
- `Manager.BindDrag` 超过拖动阈值后创建一个 [DragPreview](../src/DragPreview.cs)，多选时在图标角落显示数量。指针坐标和放置命中使用屏幕物理像素，预览窗口不激活、不接收鼠标。在丢失捕获时同时撤销源图标淡化、预览和目标高亮。
- 外部和内部拖动共用 `DragHint`。亮边覆盖在内容上，不改变布局。映射格不接收放置。
- 毛玻璃使用全局布尔值和单格可空覆盖值。设置中心预览仅模糊背景图层。每个开启毛玻璃的桌面窗格下方有一个同尺寸、不可激活且鼠标穿透的背景窗口。用 Windows.UI.Composition 的 HostBackdropBrush 模糊背景，用 RectangleClip 按实际物理尺寸和 DPI 裁剪模糊层，收起时半径至多为当前高度的一半。窗格和背景在桌面排序中相邻。系统不支持时回退到着色背景。关闭开关或完全透明时清除效果和裁剪区域。

### 窗口和图像占用

- `Program.Main` 在创建 WPF 应用前设置 `RenderMode.SoftwareOnly`，栖格进程中的小窗口使用软件渲染。
- `Files.IconAsync` 合并同一路径的并发请求。快捷方式在 STA 工作线程中优先读取指定的本地图标，普通文件与剩余项目再按系统图像列表及图标索引复用位图。两层缓存均对已加载的图像使用弱引用，最后一个可视控件释放图像后，垃圾回收器即可回收位图。

### 布局与版本兼容

DesktopSession 在 desktop-owner.txt 记录会话标识。Suspend 保留标识，Finish 正常归还后清除。下次启动若发现标识，先取得新会话并按磁盘布局归还，保持暂停直至用户点击恢复整理。收回完成后才重新建立文件监视器。0.5.15 升级时会核验并移除上版安装的助手及还原入口。

从 0.5.13 起，正常退出先保存布局，停用文件监视器，再由 `DesktopStorage.ReturnOnExit` 原子写入 `desktop-return.json` 并逐个移回个人桌面。启动或解除冲突后，`CollectOnStart` 在启动文件监视器前核对路径、卷号、文件 ID、创建时间和类型。仅普通格内已登记的收纳原件参与。清单可在中途退出后重放，收纳路径冲突时保留待处理记录。此流程不改分组、手动顺序和自动分类排除项。清单包含本机路径，请勿提交。

正式安装版和便携版的配置根目录均为 `%USERPROFILE%\.QiGeDesktop`。旧预览版 `%USERPROFILE%\.QiGeDesktop-Preview-050` 保留独立，正式版不自动读入其中的布局和任务栏偏好。`Store.Save` 将 JSON 先写到同目录临时文件，再替换 `layout.json`，已有布局会留下 `layout.json.bak`。`before-sort.json` 用于撤销上次整理。布局、备份、日志和诊断输出可能包含本机路径或桌面坐标，请勿提交到仓库。

- 新目录没有主布局和备份时，`Store.Migrate` 尝试从 `%LOCALAPPDATA%\QiGeDesktop` 导入旧版配置。缺少 `SnapTiles` 且 `OpenMs` 等于 300 的旧布局会使用 60 毫秒。不要在每次读取时重设用户后来选择的延时。
- 0.2 版的 `%USERPROFILE%\栖格文件` 可能含有真实文件。`TileFiles.AdoptLegacy` 只在原位建立引用。迁移和卸载都应保留原件。
- `TileAlignment` 将窗口的物理像素坐标转换为相对显示器工作区的逻辑坐标。拖动结束后立即保存，退出前再次读取窗口位置。收起时保留展开高度，避免临时换屏或边缘限位覆盖已保存的位置。

## 调试与恢复

运行 `tests/verify.ps1` 时使用实际运行的程序路径。它只读取 Shell 状态、核对图标和抽样构建菜单，不触发文件命令。额外的非壁纸开发检查仅在构建指定 `-p:QiGeChecks=true` 时编译，正式包不包含它们。

设置中心通过 Windows DWM 使用 Acrylic，失效时回退到浅色渐变。图标右键用 Shell 项的 IContextMenu，格子标题和空白处使用栖格菜单。启动时只清理指向本程序的旧菜单项。

开机自启使用 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下的 `QiGe.Desktop`，默认关闭。普通实例共享同一会话互斥量，切换编译版本前应先正常退出旧版。

**旧版恢复。** 0.5.15 启动时通过 `IconLease.Recover` 处理旧版遗留的 `restore-icons.pending`，正常整理不需要隐藏图标。若遗留状态无法清除，请先正常退出栖格，再执行 `栖格桌面.exe --restore`，检查桌面右键“查看 → 显示桌面图标”。不要手工删除恢复标记。

**只读诊断。** 运行中的版本应与 `tests/verify.ps1` 指向的程序一致。脚本调用 `--probe-readonly --icons`，最后一个参数是诊断文件路径。请在格子可见且 Windows“显示桌面图标”已开启的环境检查 `NativeListVisible = True`、`NativeListClipped = False` 和 `LooseVisible = 0`。旧版引用可能使 `DesktopReferences` 非零。诊断结果只说明窗口和 Shell 状态，还需测试实际粘贴和壁纸事件。

**壁纸交互。** 复测格子间、原生图标间隙和收起后露出的区域。拖动跨过标题栏，确认捕获和释放行为。分别记录任务栏美化开关的影响，参见[壁纸验收步骤](HOME-TEST.md)。
