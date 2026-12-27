# 栖格桌面开发说明

[返回项目首页](../README.md) · [新电脑接手](HANDOFF.md) · [使用说明](USAGE.md) · [测试与验收](TESTING.md)

本文对应 0.4.15 精简版。运行主程序会读取当前用户布局并注册快捷键。请直接在真实桌面验证，不再提供独立壁纸测试程序。

## 在 Windows 上构建

构建环境为 Windows 11 x64、PowerShell 7 和 .NET 10 x64 SDK。默认编译目标为 `net48`，安装版和精简便携版均使用系统自带的 .NET Framework 4.8 或更高版本。最终用户无需安装 .NET 10。运行界面测试需要已登录的交互式桌面和 Windows 资源管理器。

首次构建精简版需要联网，从 NuGet 还原 `Microsoft.NETFramework.ReferenceAssemblies.net48`、`System.Text.Json` 及相关依赖。引用程序集只用于编译，运行所需 DLL 随包提供。缓存目录为 `.build/packages/`。

在仓库根目录打开 PowerShell 7。`-Sdk` 接受包含 `dotnet.exe`、`sdk`、`shared` 和 `host` 的安装根目录。先核对 SDK 和运行时版本，再构建。

```powershell
$sdk = Split-Path -Parent (Get-Command dotnet.exe -ErrorAction Stop).Source
dotnet --version
dotnet --list-runtimes
.\build.ps1 -Sdk $sdk -CompileOnly
.\build.ps1 -Sdk $sdk -Installer -Zip
# 安装并启动同一版本，再执行只读核对
.\tests\verify.ps1
```

| 操作 | 产物与用途 |
| --- | --- |
| `-CompileOnly` | 仅编译 Release，输出到 `src/bin/Release/`。不执行发布与打包。 |
| 不加参数 | 发布精简版至 `.build/compact/栖格桌面/`。 |
| `-Installer` | 生成 `dist/栖格桌面-0.4.15-安装程序-x64.exe` 和 SHA-256 校验文件。仅支持精简版。 |
| `-Zip` | 在仓库根目录生成精简便携包 `栖格桌面-0.4.15-win-x64.zip` 并输出 SHA-256。 |
| `-FullRuntime -Stage -Zip` | 仅在需要自带 .NET 10 运行库的便携版时使用。发布至 `.build/stage/栖格桌面/`，在仓库根目录生成 `栖格桌面-0.4.15-win-x64-dotnet10.zip`。 |

**发布前使用干净的暂存目录。** 脚本不会清除上次构建留下的文件。精简版应保留一个主程序、对应的 `.exe.config`、依赖 DLL、第三方声明和使用说明。安装包编译脚本会拒绝混有旧版 `runtime/` 或 .NET 10 主程序文件的目录。

备用便携包的目标是 `net10.0-windows` 和 `win-x64`。脚本从 SDK 目录选择稳定版 10.0.x 的 `host/fxr`、`Microsoft.NETCore.App` 和 `Microsoft.WindowsDesktop.App`，放入 `runtime/`。使用 `-FullRuntime` 时建议同时使用 `-Stage`，否则将写到根目录的 `栖格桌面/`，可能与正在运行的程序冲突。`-SkipRuntime` 只适合已有完整运行库的本地增量调试。

用户文档维护在 [USAGE.md](USAGE.md)。构建脚本将它复制为便携包内的 `使用说明.txt`。更新版本时同步检查项目文件、应用清单、设置页、验证日志标题、压缩包文件名和文档版本。

## Windows 安装包

[构建脚本](../installer/compile.ps1)首次运行时下载 [Inno Setup 编译工具 6.7.3](https://www.nuget.org/packages/Tools.InnoSetup/6.7.3) 和[同版本简体中文翻译](https://github.com/jrsoftware/issrc/blob/is-6_7_3/Files/Languages/Unofficial/ChineseSimplified.isl)。两个文件按固定 SHA-256 校验，缓存在 `.build/` 中。安装过程不依赖网络。

[安装脚本](../installer/QiGe.iss)采用当前用户安装，使用固定的 AppId `QiGeDesktop`。新安装时可选择安装目录和是否创建桌面快捷方式。开始菜单入口带 `--settings`。安装程序检测 .NET Framework 4.8 或更高版本。0.4.5 至 0.4.14 精简版可直接在原目录覆盖更新至 0.4.15，保留布局、分组和设置。已安装 0.4.1 完整版的用户需先卸载旧版，再安装精简版，避免混用两种运行库。

确认安装或卸载时，通过退出事件请求正在运行的实例保存布局并恢复桌面。安装只迁移原先启用的栖格启动项。卸载前即使主实例已退出，也要检查 `restore-icons.pending`。标记仍在时中止卸载，保留恢复所需的程序和数据。详见[调试与恢复](#调试与恢复)。

交互卸载时，“同时删除本机布局和设置”默认不勾选。用户选择后点“下一步”，再确认卸载。静默卸载默认保留数据，只有显式传入 `/PURGEDATA=1` 才会清理。清理时须同时处理 `%USERPROFILE%\.QiGeDesktop` 和 `%LOCALAPPDATA%\QiGeDesktop`，否则 `Store.Migrate` 可能在下次启动时重新导入旧布局。

清理范围限于栖格生成的布局与设置、自动备份、整理快照和日志。只处理已知文件，保留其他文件，不沿布局中的路径删除原件。注意保护旧版 `%USERPROFILE%\栖格文件`，也要保留用户另行导出的 JSON。验证步骤见[测试说明](TESTING.md)，安装流程回归脚本见 [tests/installer.ps1](../tests/installer.ps1)。

## 从哪段代码开始

| 开发任务 | 源文件与入口 |
| --- | --- |
| 启动、单实例、暂停与退出 | [Program.cs](../src/Program.cs) 中的 `Program.Main`、`Manager` 和 `IconLease` |
| 两套运行环境共用的路径、通配符与文件枚举 | [Platform.cs](../src/Platform.cs) 中的 `Platform`，注意递归查找时跳过重解析点 |
| 布局、分类、图标缓存与文件引用 | [Model.cs](../src/Model.cs) 和 [TileFiles.cs](../src/TileFiles.cs) |
| 格子窗口、收起、拖动与对齐 | [TileWindow.cs](../src/TileWindow.cs) 和 [TileAlignment.cs](../src/TileAlignment.cs) |
| 读取资源管理器、图标去重与恢复 | [Native.cs](../src/Native.cs)、[DesktopSnapshot.cs](../src/DesktopSnapshot.cs) 和 [VirtualDesktop.cs](../src/VirtualDesktop.cs) |
| 设置界面和通用控件 | [Settings.cs](../src/Settings.cs) 和 [UI.cs](../src/UI.cs) |
| 原生文件菜单和快捷方式图标 | [ShellMenu.cs](../src/ShellMenu.cs) 和 [ShortcutIcons.cs](../src/ShortcutIcons.cs) |
| 设置中心背景和实机检查 | [Glass.cs](../src/Glass.cs)、[CompositionGlass.cs](../src/CompositionGlass.cs) 和 [verify.ps1](../tests/verify.ps1) |

### 未分组桌面图标的排序

“设置中心 → 格子与图标 → 桌面图标自动排序”将排序方式和方向保存到 `Profile.DesktopSort` 和 `DesktopSortDescending`。旧布局默认使用 `system`，跟随 Windows。其余选项为 `name`、`size`、`modified`。桌面排序独立于新项目分类规则和格内的 `Tile.Sort`，不改动格子的路径列表。

[DesktopOrder.cs](../src/DesktopOrder.cs) 在读取快照的 STA 线程上合并个人和公共桌面项目，用 Windows 的 `StrCmpLogicalW` 比较 Shell 显示名称，按桌面文件本身的字节数和 UTC 修改时间排序。跨目录直接比较 PIDL 可能先按父目录分组。快捷方式不解析目标。以系统标识 `::{20D04FE0-3AEA-1069-A2D8-08002B30309D}` 识别“此电脑”，避免改名或语言变化影响判断。

`DesktopGrid.Pack` 只给未入格的图标分配位置。“此电脑”若在其中，升序和降序都放在首位。从主屏开始，按列从上到下填充网格，避开可见格子。桌面项目移入或移出格子后重新补位，不写入资源管理器的排列设置或原始坐标。

### 桌面图标的网格和尺寸

[DesktopGrid.cs](../src/DesktopGrid.cs) 根据资源管理器视图的 GetSpacing、排列标志和各屏桌面项目坐标还原网格。已经入格的图标仅作为网格原点样本，未分组项目和可见窗格占据落点。拖动只更新本次接管的虚拟位置，不写入资源管理器。选择“跟随 Windows”时，按“将图标与网格对齐”吸附空位，按“自动排列图标”逐列补位。两个选项均关闭时保留自由拖动。

图标的系统尺寸按桌面 DPI 换算成实际像素。GetSpacing 和 GetItemPosition 已是物理坐标。移动到目标显示器后，再按图标窗口的 DPI 换算 WPF 尺寸。格内“跟随桌面”与未分组图标使用相同的目标像素，解码和缓存也按像素大小分开。

### 启动时的图标去重

开启“隐藏桌面上的重复图标”时，有桌面项目入格或启用了桌面自动排序，启动阶段就要准备接管。读取桌面快照、核对已入格项目并准备未分组图标窗口后，确认保护进程就绪，再由 `IconLease` 接管系统图标并显示格子。关闭去重，或使用“跟随 Windows”且没有桌面项目入格时，直接显示格子并保留原生图标。隐藏格子、暂停、关闭去重或退出均要恢复原生图标。

格子在准备时透明且禁用输入，最迟在启动等待计时器触发时显示，默认等待 2.5 秒。此时若还没完成接管，保留原生图标，后台继续尝试。用户原本已隐藏图标时，沿用用户设置。

`Native.ArrangeDesktop` 先核对桌面宿主上方的窗口顺序。已有可用的栖格窗口时优先复用。在 Progman 承载桌面时可用 `HWND_BOTTOM` 定位首个窗格并复查其位置，后续窗口依次排在栖格自己的窗口下方。WorkerW 承载桌面时按宿主实际位置排列。仅调整栖格自己的窗口。切换系统图标前再次核对层级。

定位短暂失败时分别等待 40、100、220 毫秒，复用快照和窗口。每次重试都通过 `SyncVirtual` 重新核对分组，防止漏掉等待期间的移出操作。持续失败时保留或恢复原生图标，并在日志中记录系统错误码或顺序变化。切换显示器、关闭去重或退出时，旧的异步准备结果不得再次隐藏系统图标。恢复标记和保护进程见[调试与恢复](#调试与恢复)。

### 拖入一个文件时发生什么

1. 外部拖放由 `TileWindow` 调用 `Manager.DropItems`。`TileFiles.Effect` 优先选择 Link，来源只支持 Copy 时也可读取路径。**不要返回 Move**，否则来源可能删除原件。映射格不参与拖放。通过 Delete 或 Windows 右键菜单删除时会影响源目录中的原件。
2. `LinkItems` 通过 `TileFiles.Link` 检查路径和容量，再由 `Profile.Assign` 去重并更新格子。跨格拖动沿用同一个引用。拖回桌面时 `RemoveRef` 解除分组并记录自动分类排除项。
3. 启用图标去重后，`Manager` 在独立 STA 线程取回桌面快照。需要替换时，`PrepareDesktop` 先排除已入格项目，在 WPF 线程分批准备剩余图标窗口，再切换原生图标。后续拖入时，`Park` 只隐藏新入格的图标，`ReferencesChanged` 合并受影响格子的更新。

### 设置中心与延时

图标尺寸、格子选择、查找范围、快捷键和两项延时使用统一的下拉列表样式。检查窄屏排版时，留意较长的格子名称和说明文字是否遮挡下拉按钮，并确认选中项与展开列表的显示一致。

“壁纸交互”按 `Profile.Normalize` 处理后的实际值显示延时。`OpenMs` 的范围为 0 至 3000 毫秒，0 表示立即展开。`CloseMs` 的范围为 150 至 10000 毫秒。当前值不在预设列表时也应作为选项显示，打开设置页不应改变它。旧版默认值迁移见[布局与版本兼容](#布局与版本兼容)。

### 拖动与外观

文件监视器收到快捷方式改名通知时，`Profile.RenameReference` 忽略原路径后追加 `~RF`、六位十六进制字符和 `.TMP` 的替换副本。真实改名应保留原顺序。`RepairShortcutReferences` 只修复已消失的替换副本，要求原快捷方式存在且没有被分组或排除。此流程只操作布局引用。

`NotifyFolder` 将新建后尚未分类的路径跟随改名更新，忽略临时替换副本。已删除项从待分类集合移除。文件原地保存时只刷新相关的按修改时间排序的格子。桌面按大小或修改时间排序时同步刷新桌面快照。

- [DeleteSelection.cs](../src/DeleteSelection.cs) 将选中项的原始路径交给 Windows 文件操作接口。点击图标时从当前窗口接收 Delete。桌面框选后若焦点仍在资源管理器桌面，仅在此选区内检查新的按键，不注册全局 Delete 热键。确认前后通过不跟随重解析点的文件句柄读取卷标识、文件编号、创建时间、写入时间、类型和大小。提交文件操作前有一项不符就中止整批。回收后仅清理确认已消失的引用和手动排除记录。
- [AppShortcuts.cs](../src/AppShortcuts.cs) 单独在 STA 线程读取 Windows 应用列表。已有快捷方式复制原链接，注册应用使用 Shell 项目标识创建快捷方式，避免依赖版本目录。名称冲突时展示各自的目标，已知文件夹路径的展开仅用于显示和检索。自定义名称不改应用标识，也不覆盖现有链接。
- [TileSelection.cs](../src/TileSelection.cs) 中的 `IconCard` 统一绘制悬停和选中背景。格内从空白处开始框选，由当前窗格捕获鼠标，命中范围裁至可见内容。刷新时按路径保留仍存在的选中项。临时隐藏格子时清空选择。桌面未监听点击时，窗格失去焦点也会清空选择。
- [Native.cs](../src/Native.cs) 中的 `DesktopWindow` 在首次显示前为窗格、图标、拖动预览和选框设置工具窗口标记。后两者还需要鼠标穿透。设置中心保留普通窗口行为。
- [DesktopSelection.cs](../src/DesktopSelection.cs) 在接管期间有未分组图标时检查鼠标主键状态。只有从桌面空白处开始的拖动才会框选。选框是临时、无激活、鼠标穿透的窗口，排在格子和图标之间。Ctrl 反选和 Shift 追加使用起点快照，图标入格、移除及还原桌面时清理选中状态。
- [DesktopGrid.cs](../src/DesktopGrid.cs) 在手动排列时先保留未移动图标的位置，再放置光标抓住的图标，最后按格内显示顺序寻找其他项目的邻近空位。自动排列和桌面排序继续按原有规则计算。
- [ShellMenu.cs](../src/ShellMenu.cs) 用桌面视图构造多选菜单。包含非桌面项目时，创建临时 Shell 结果视图统一解析不同目录下的原件，关闭菜单后释放。若任何项目解析失败，则不执行操作。
- `Manager.BindDrag` 超过拖动阈值后创建一个 [DragPreview](../src/DragPreview.cs)，多选时在图标角落显示数量。指针坐标和放置命中使用屏幕物理像素，预览窗口不激活、不接收鼠标。在丢失捕获时同时撤销源图标淡化、预览和目标高亮。
- 外部拖入通过 `ExternalDrag` 判断 Link 或 Copy，与内部拖动共用 `DragHint`。亮边覆盖在内容上，不改变布局。映射格不接收放置。
- 毛玻璃使用全局布尔值和单格可空覆盖值。设置中心预览仅模糊背景图层。每个开启毛玻璃的桌面窗格下方有一个同尺寸、不可激活且鼠标穿透的背景窗口。用 Windows.UI.Composition 的 HostBackdropBrush 模糊背景，用 RectangleClip 按实际物理尺寸和 DPI 裁剪模糊层，收起时半径至多为当前高度的一半。窗格和背景在桌面排序中相邻。系统不支持时回退到着色背景。关闭开关或完全透明时清除效果和裁剪区域。

### 窗口和图像占用

- `Program.Main` 在创建 WPF 应用前设置 `RenderMode.SoftwareOnly`，栖格进程中的小窗口使用软件渲染。
- `Park` 暂存刚隐藏的图标窗口，便于立即拖出时复用。`ReleaseParked` 在空闲时关闭这些窗口，避开拖动和窗口准备过程。
- `Files.IconAsync` 合并同一路径的并发请求。快捷方式在 STA 工作线程中优先读取指定的本地图标，普通文件与剩余项目再按系统图像列表及图标索引复用位图。两层缓存均对已加载的图像使用弱引用，最后一个可视控件释放图像后，垃圾回收器即可回收位图。

### 布局与版本兼容

配置根目录为 `%USERPROFILE%\.QiGeDesktop`。`Store.Save` 将 JSON 先写到同目录临时文件，再替换 `layout.json`，已有布局会留下 `layout.json.bak`。`before-sort.json` 用于撤销上次整理。布局、备份、日志和诊断输出可能包含本机路径或桌面坐标，请勿提交到仓库。

- 新目录没有主布局和备份时，`Store.Migrate` 尝试从 `%LOCALAPPDATA%\QiGeDesktop` 导入旧版配置。缺少 `SnapTiles` 且 `OpenMs` 等于 300 的旧布局会使用 60 毫秒。不要在每次读取时重设用户后来选择的延时。
- 0.2 版的 `%USERPROFILE%\栖格文件` 可能含有真实文件。`TileFiles.AdoptLegacy` 只在原位建立引用。迁移和卸载都应保留原件。
- `TileAlignment` 将窗口的物理像素坐标转换为相对显示器工作区的逻辑坐标。拖动结束后立即保存，退出前再次读取窗口位置。收起时保留展开高度，避免临时换屏或边缘限位覆盖已保存的位置。

## 调试与恢复

运行 `tests/verify.ps1` 时使用实际运行的程序路径。它只读取 Shell 状态、核对图标和抽样构建菜单，不触发文件命令。额外的非壁纸开发检查仅在构建指定 `-p:QiGeChecks=true` 时编译，正式包不包含它们。

设置中心通过 Windows DWM 使用 Acrylic，失效时回退到浅色渐变。图标右键用 Shell 项的 IContextMenu，格子标题和空白处使用栖格菜单。启动时只清理指向本程序的旧菜单项。

开机自启使用 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下的 `QiGe.Desktop`，默认关闭。普通实例共享同一会话互斥量，切换编译版本前应先正常退出旧版。

**图标保护流程必须保留。** 桌面项目超过 400 个、快照不完整或保护进程未就绪时，应保留原生图标。切换前 `IconLease` 写入带会话标识的 `restore-icons.pending`，再通过 `IFolderView2` 设置 `FWF_NOICONS`。正常释放、异常退出后的保护进程和下次启动都可尝试恢复。故障排查时不要手工删除待恢复标记。先退出普通实例，再运行 `栖格桌面.exe --restore`。仍未显示时检查桌面右键菜单中的“查看 → 显示桌面图标”。

`--probe-readonly` 和 `--check-virtual` 均需在最后传入诊断输出文件路径，建议选用新文件，避免覆盖已有记录。前者只读取桌面状态。请使用正在运行的那个 EXE，检查代码会比对进程路径和右键菜单命令，跨版本运行可能误报格子不可见。当前版本的 `Menu` 应为 `False`。后者会在真实桌面上临时切换系统图标并验证系统重新显示图标后的自动去重，需至少两个可用快捷方式，且栖格常规实例和腾讯桌面整理均已退出。仅在可控的测试桌面中执行后者。`--guard` 由主进程管理，无需手动启动。

**壁纸交互的回归边界**是格子之间、圆角外、替代图标间隙和收起后露出的区域。保持独立小窗口，避免添加覆盖桌面的透明层或全局鼠标钩子。窗口命中检查和网页事件测试都不能证明 Wallpaper Engine 已收到真实输入。发布说明应单独标注实机验证状态。
