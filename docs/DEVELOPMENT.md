# 栖格桌面开发说明

[返回项目首页](../README.md) · [使用说明](USAGE.md) · [测试与验收](TESTING.md)

本文对应 0.4.0。第一次调试建议从独立壁纸实验窗口开始。直接运行主程序会读取当前用户的布局，注册快捷键，并按设置接入桌面右键菜单。

## 在 Windows 上构建

使用 Windows 11 x64、PowerShell 7 和 Windows x64 版 .NET 10 SDK。当前构建使用 SDK 10.0.405，便携包内的 .NET 和 Windows Desktop 运行时均为 10.0.16。项目目标是 `net10.0-windows` 和 `win-x64`，没有第三方 NuGet 包依赖。运行界面测试需要已登录的交互式桌面和 Windows 资源管理器。

在仓库根目录打开 PowerShell 7。`-Sdk` 接受包含 `dotnet.exe`、`sdk`、`shared` 和 `host` 的安装根目录。先核对 SDK 和运行时版本，再构建。

```powershell
$sdk = Split-Path -Parent (Get-Command dotnet.exe -ErrorAction Stop).Source
dotnet --version
dotnet --list-runtimes
.\build.ps1 -Sdk $sdk -CompileOnly
.\build.ps1 -Sdk $sdk -Stage -Zip
.\tests\verify.ps1 -AppDir '.\.build\stage\栖格桌面' -Output '.\.build\qa'
```

| 操作 | 产物与用途 |
| --- | --- |
| `-CompileOnly` | 仅编译 Release，输出到 `src/bin/Release/`。不执行发布与打包。 |
| `-Stage` | 将发布目录改为 `.build/stage/栖格桌面/`。省略时写入根目录下的 `栖格桌面/`，可能与正在运行的程序冲突。 |
| `-Zip` | 将整个发布目录压缩为 `栖格桌面-0.4.0-win-x64.zip`，输出 SHA-256，同名压缩包会被替换。 |
| `-SkipRuntime` | 跳过运行时和许可文件的复制。仅建议用于已有完整运行时的本地增量调试。 |

**发布前使用干净的暂存目录。** 脚本不会清除上次构建留下的文件。它从 SDK 安装目录分别选择最高的稳定版 10.0.x `host/fxr`、`Microsoft.NETCore.App` 和 `Microsoft.WindowsDesktop.App`。复现版本时可向 `-Sdk` 指定单独解压的 SDK 根目录。项目采用框架依赖发布，启动器优先查找包内的 `runtime/`。分发时保留整个目录，包括运行时许可、第三方声明、DLL、配置文件、使用说明和网页样例。

用户文档维护在 [USAGE.md](USAGE.md)。构建脚本将它复制为便携包内的 `使用说明.txt`。更新版本时同步检查项目文件、应用清单、设置页、验证日志标题、压缩包文件名和文档版本。

## 从哪段代码开始

| 开发任务 | 源文件与入口 |
| --- | --- |
| 启动、单实例、暂停与退出 | [Program.cs](../src/Program.cs) 中的 `Program.Main`、`Manager` 和 `IconLease` |
| 布局、分类、图标缓存与文件引用 | [Model.cs](../src/Model.cs) 和 [TileFiles.cs](../src/TileFiles.cs) |
| 格子窗口、收起、拖动与对齐 | [TileWindow.cs](../src/TileWindow.cs) 和 [TileAlignment.cs](../src/TileAlignment.cs) |
| 读取资源管理器、图标去重与恢复 | [Native.cs](../src/Native.cs)、[DesktopSnapshot.cs](../src/DesktopSnapshot.cs) 和 [VirtualDesktop.cs](../src/VirtualDesktop.cs) |
| 设置界面和通用控件 | [Settings.cs](../src/Settings.cs) 和 [UI.cs](../src/UI.cs) |
| 交互实验和自动检查 | [Lab.cs](../src/Lab.cs)、[Checks.cs](../src/Checks.cs)、[WallpaperChecks.cs](../src/WallpaperChecks.cs) 和 [网页样例](../wallpaper/index.html) |

### 拖入一个文件时发生什么

1. 外部拖放由 `TileWindow` 调用 `Manager.DropItems`。`TileFiles.Effect` 优先选择 Link，来源只支持 Copy 时也可读取路径。**不要返回 Move**，否则来源可能删除原件。映射目录只读。
2. `LinkItems` 通过 `TileFiles.Link` 检查路径和容量，再由 `Profile.Assign` 去重并更新格子。跨格拖动沿用同一个引用。拖回桌面时 `RemoveRef` 解除分组并记录自动分类排除项。
3. 启用图标去重后，`Manager` 在独立 STA 线程取回桌面快照，在 WPF 线程分批准备图标窗口。首次分组桌面项目时，先提交未分组图标的渲染，再切换原生图标。已处于替代显示状态时，`Park` 只隐藏新入格的图标，`ReferencesChanged` 合并受影响格子的更新。性能比较应分别记录预载、首次切换和后续拖入耗时。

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

`--probe-readonly` 和 `--check-virtual` 均需在最后传入诊断输出文件路径，建议选用新文件，避免覆盖已有记录。前者只读取桌面状态，后者会在真实桌面上临时切换系统图标，需至少两个可用快捷方式，且栖格常规实例和腾讯桌面整理均已退出。仅在可控的测试桌面中执行后者。`--guard` 由主进程管理，无需手动启动。

**壁纸交互的回归边界**是格子之间、圆角外、替代图标间隙和收起后露出的区域。保持独立小窗口，避免添加覆盖桌面的透明层或全局鼠标钩子。窗口命中检查、程序内部消息计数和网页事件测试都不能证明 Wallpaper Engine 已收到真实输入。发布说明应单独标注实机验证状态。
