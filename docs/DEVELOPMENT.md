# 栖格桌面开发说明

[返回项目首页](../README.md) · [新电脑接手](HANDOFF.md) · [使用说明](USAGE.md) · [测试与验收](TESTING.md)

本文对应 0.4.2 精简版。第一次调试建议从独立壁纸实验窗口开始。直接运行主程序会读取当前用户的布局，注册快捷键，并按设置接入桌面右键菜单。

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
.\tests\verify.ps1 -AppDir '.\.build\compact\栖格桌面' -Output '.\.build\qa'
```

| 操作 | 产物与用途 |
| --- | --- |
| `-CompileOnly` | 仅编译 Release，输出到 `src/bin/Release/`。不执行发布与打包。 |
| 不加参数 | 发布精简版至 `.build/compact/栖格桌面/`。 |
| `-Installer` | 生成 `dist/栖格桌面-0.4.2-安装程序-x64.exe` 和 SHA-256 校验文件。仅支持精简版。 |
| `-Zip` | 在仓库根目录生成精简便携包 `栖格桌面-0.4.2-win-x64.zip` 并输出 SHA-256。 |
| `-FullRuntime -Stage -Zip` | 仅在需要自带 .NET 10 运行库的便携版时使用。发布至 `.build/stage/栖格桌面/`，在仓库根目录生成 `栖格桌面-0.4.2-win-x64-dotnet10.zip`。 |

**发布前使用干净的暂存目录。** 脚本不会清除上次构建留下的文件。精简版应保留两个 EXE 及各自的 `.exe.config`、依赖 DLL、第三方声明、使用说明和网页样例。安装包编译脚本会拒绝混有旧版 `runtime/` 或 .NET 10 主程序文件的目录。

备用便携包的目标是 `net10.0-windows` 和 `win-x64`。脚本从 SDK 目录选择稳定版 10.0.x 的 `host/fxr`、`Microsoft.NETCore.App` 和 `Microsoft.WindowsDesktop.App`，放入 `runtime/`。使用 `-FullRuntime` 时建议同时使用 `-Stage`，否则将写到根目录的 `栖格桌面/`，可能与正在运行的程序冲突。`-SkipRuntime` 只适合已有完整运行库的本地增量调试。

用户文档维护在 [USAGE.md](USAGE.md)。构建脚本将它复制为便携包内的 `使用说明.txt`。更新版本时同步检查项目文件、应用清单、设置页、验证日志标题、压缩包文件名和文档版本。

## Windows 安装包

[构建脚本](../installer/compile.ps1)首次运行时下载 [Inno Setup 编译工具 6.7.3](https://www.nuget.org/packages/Tools.InnoSetup/6.7.3) 和[同版本简体中文翻译](https://github.com/jrsoftware/issrc/blob/is-6_7_3/Files/Languages/Unofficial/ChineseSimplified.isl)。两个文件按固定 SHA-256 校验，缓存在 `.build/` 中。安装过程不依赖网络。

[安装脚本](../installer/QiGe.iss)采用当前用户安装，使用固定的 AppId `QiGeDesktop`。新安装时可选择安装目录和是否创建桌面快捷方式。开始菜单入口带 `--settings`。安装程序检测 .NET Framework 4.8 或更高版本。已安装 0.4.1 完整版的用户需先卸载旧版，再安装精简版，避免混用两种运行库。

确认安装或卸载时，通过退出事件请求旧版保存并恢复桌面，等待互斥体及图标恢复标志消失。只迁移原先启用的栖格启动项。卸载保留布局和用户原件。安装流程回归测试见 [tests/installer.ps1](../tests/installer.ps1)。

## 从哪段代码开始

| 开发任务 | 源文件与入口 |
| --- | --- |
| 启动、单实例、暂停与退出 | [Program.cs](../src/Program.cs) 中的 `Program.Main`、`Manager` 和 `IconLease` |
| 两套运行环境共用的路径、通配符与文件枚举 | [Platform.cs](../src/Platform.cs) 中的 `Platform`，注意递归查找时跳过重解析点 |
| 布局、分类、图标缓存与文件引用 | [Model.cs](../src/Model.cs) 和 [TileFiles.cs](../src/TileFiles.cs) |
| 格子窗口、收起、拖动与对齐 | [TileWindow.cs](../src/TileWindow.cs) 和 [TileAlignment.cs](../src/TileAlignment.cs) |
| 读取资源管理器、图标去重与恢复 | [Native.cs](../src/Native.cs)、[DesktopSnapshot.cs](../src/DesktopSnapshot.cs) 和 [VirtualDesktop.cs](../src/VirtualDesktop.cs) |
| 设置界面和通用控件 | [Settings.cs](../src/Settings.cs) 和 [UI.cs](../src/UI.cs) |
| 交互实验和自动检查 | [Lab.cs](../src/Lab.cs)、[Checks.cs](../src/Checks.cs)、[WallpaperChecks.cs](../src/WallpaperChecks.cs) 和 [网页样例](../wallpaper/index.html) |

### 拖入一个文件时发生什么

1. 外部拖放由 `TileWindow` 调用 `Manager.DropItems`。`TileFiles.Effect` 优先选择 Link，来源只支持 Copy 时也可读取路径。**不要返回 Move**，否则来源可能删除原件。映射目录只读。
2. `LinkItems` 通过 `TileFiles.Link` 检查路径和容量，再由 `Profile.Assign` 去重并更新格子。跨格拖动沿用同一个引用。拖回桌面时 `RemoveRef` 解除分组并记录自动分类排除项。
3. 启用图标去重后，`Manager` 在独立 STA 线程取回桌面快照。启动时若没有桌面项目入格，继续显示系统图标。需要替换时，`PrepareDesktop` 先排除已入格项目，在 WPF 线程分批准备剩余图标窗口，再切换原生图标。后续拖入时，`Park` 只隐藏新入格的图标，`ReferencesChanged` 合并受影响格子的更新。

### 窗口和图像占用

- `Program.Main` 在创建 WPF 应用前设置 `RenderMode.SoftwareOnly`，栖格进程中的小窗口使用软件渲染。
- `Park` 暂存刚隐藏的图标窗口，便于立即拖出时复用。`ReleaseParked` 在空闲时关闭这些窗口，避开拖动和窗口准备过程。
- `Files.IconAsync` 合并同一路径的并发请求。`ReadIcon` 按系统图像列表及图标索引复用位图，保留不同快捷方式和自定义文件夹的图标差异。两层缓存均对已加载的图像使用弱引用，最后一个可视控件释放图像后，垃圾回收器即可回收位图。

### 布局与版本兼容

配置根目录为 `%USERPROFILE%\.QiGeDesktop`。`Store.Save` 将 JSON 先写到同目录临时文件，再替换 `layout.json`，已有布局会留下 `layout.json.bak`。`before-sort.json` 用于撤销上次整理。布局、备份、日志和诊断输出可能包含本机路径或桌面坐标，请勿提交到仓库。

- 新目录没有主布局和备份时，`Store.Migrate` 尝试从 `%LOCALAPPDATA%\QiGeDesktop` 导入旧版配置。缺少 `SnapTiles` 且 `OpenMs` 等于 300 的旧布局会使用 60 毫秒。不要在每次读取时重设用户后来选择的延时。
- 0.2 版的 `%USERPROFILE%\栖格文件` 可能含有真实文件。`TileFiles.AdoptLegacy` 只在原位建立引用。迁移和卸载都应保留原件。
- `TileAlignment` 将窗口的物理像素坐标转换为相对显示器工作区的逻辑坐标。拖动结束后立即保存，退出前再次读取窗口位置。收起时保留展开高度，避免临时换屏或边缘限位覆盖已保存的位置。

## 调试与恢复

```powershell
dotnet run --project .\src\QiGe.csproj -- --lab
```

这条命令打开模拟壁纸和两个实验格子。便携包中的 `壁纸交互测试.exe` 是同一个启动器的副本，`Program.Main` 根据文件名进入同一模式。自动检查用独立目录保存测试布局，结果见 `.build/qa/verification.txt`。

正常模式默认在当前用户的 `HKCU\Software\Classes\DesktopBackground\shell` 下登记设置和退出入口，正常退出时清理。开机自启使用 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下的 `QiGe.Desktop`，默认关闭。普通实例共享同一会话互斥量，切换编译版本前应先正常退出旧版。

**图标保护流程必须保留。** 桌面项目超过 400 个、快照不完整或保护进程未就绪时，应保留原生图标。切换前 `IconLease` 写入带会话标识的 `restore-icons.pending`，再通过 `IFolderView2` 设置 `FWF_NOICONS`。正常释放、异常退出后的保护进程和下次启动都可尝试恢复。故障排查时不要手工删除待恢复标记。先退出普通实例，再运行 `栖格桌面.exe --restore`。仍未显示时检查桌面右键菜单中的“查看 → 显示桌面图标”。

`--probe-readonly` 和 `--check-virtual` 均需在最后传入诊断输出文件路径，建议选用新文件，避免覆盖已有记录。前者只读取桌面状态。请使用正在运行的那个 EXE，检查代码会比对进程路径和右键菜单命令，跨版本运行可能误报格子不可见或菜单未注册。后者会在真实桌面上临时切换系统图标，需至少两个可用快捷方式，且栖格常规实例和腾讯桌面整理均已退出。仅在可控的测试桌面中执行后者。`--guard` 由主进程管理，无需手动启动。

**壁纸交互的回归边界**是格子之间、圆角外、替代图标间隙和收起后露出的区域。保持独立小窗口，避免添加覆盖桌面的透明层或全局鼠标钩子。窗口命中检查、程序内部消息计数和网页事件测试都不能证明 Wallpaper Engine 已收到真实输入。发布说明应单独标注实机验证状态。
