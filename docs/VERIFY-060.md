# 栖格桌面 0.6.4 验证说明

本次应用隔离检查通过 596 项。真实壁纸请按[实测清单](WALLPAPER-061.md)单独验证。

## 0.6.4 任务栏白线

旧版在双屏打开语言面板后，两个任务栏中心都命中资源管理器创建的透明窗口，四条分隔线随即隐藏，关闭面板后恢复。隔离测试覆盖窗口类、进程身份和普通菜单等反例。实机操作见[开发交接](DEVELOPMENT-061.md)。

另按 Windows 名称升序排列后，在 0.6.3 上进行 6 轮常规和 5 轮快速 Win + D 往返，未稳定复现格外图标移位。0.6.4 不包含实验性坐标修正，暂不能认定该问题已解决。

## 0.6.3 显示桌面

双屏实测时三个格子均已收起并锁定。旧版在 Win + D 后仍报告三个可见窗口，但桌面曾盖住三个标题栏。用[回归脚本](../tests/show-desktop.ps1)记录桌面成为前台后，全部标题栏中心稳定命中格子的时间。

| 版本和模式 | 各轮采样结果 | 再按 Win + D 恢复原窗口 |
| --- | --- | --- |
| 0.6.2 正常整理 | 254、64 毫秒 | 2/2 |
| 0.6.3 正常整理 | 1、0、0、18 毫秒 | 4/4 |
| 0.6.3 纯净模式 | 全程可见格子为零 | 1/1 |
| 0.6.3 返回正常整理 | 2 毫秒 | 1/1 |

0 毫秒表示首次采样即命中。采样结果受系统调度影响，不代表每一帧都无闪烁。升级前后共同露出的 1,724 个桌面空白采样点均命中同一窗口，另有 153 个点受其他窗口遮挡。未运行 Wallpaper Engine。

## 构建与回归测试

在 Windows x64 的 PowerShell 7 中从仓库根目录运行。以下示例使用已安装的 0.5.19、0.6.0、0.6.1、0.6.2 或 0.6.3 作为原生组件来源。构建脚本会检查桌面显示组件的 SHA-256。测试版与交付版必须分别生成，安装包仅使用交付版。

~~~powershell
$sdk = Split-Path -Parent (Get-Command dotnet.exe).Source
$runtime = 'D:\QiGeDesktop'
.\build-virtual.ps1 -Sdk $sdk -Runtime $runtime -Installed -UseReleaseComponent -Checks
$out = Join-Path $PWD ('.build\virtual064\verify-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$p = Start-Process '.build\virtual064\checks\栖格桌面.exe' -ArgumentList @('--verify', ('"' + $out + '"')) -PassThru -Wait -WindowStyle Hidden
Get-Content "$out\verification.txt" -Tail 5
if ($p.ExitCode -ne 0) { throw '请检查 verification.txt' }
.\build-virtual.ps1 -Sdk $sdk -Runtime $runtime -Installed -UseReleaseComponent
.\installer\compile.ps1 -VirtualInstalled
.\tests\installer.ps1 -VirtualInstalled
~~~

隔离测试覆盖标签页分组与排序、键盘选择、折叠资源回收、屏幕布局投影与恢复、纯净模式往返、右键命令注册和卸载。安装测试使用独立应用标识、测试目录与模拟菜单键。

## 0.6.2 失效快捷方式

- 隔离测试覆盖 Steam 多库、离线库、正在下载、记录损坏、重新安装、启动器参数及扫描界面的勾选和取消。Epic Games 与 GOG Galaxy 使用模拟路径验证。
- 在 Windows 双屏电脑上覆盖升级后，对三个 Steam 库和五个游戏入口执行只读检查。识别出两个已卸载游戏，三个仍安装的游戏均未被列入清理。检查没有启动游戏或回收真实链接。
- 复测时先记录游戏的安装状态，再到「设置中心 → 桌面概览 → 扫描失效项」比对结果。只有确认已经卸载的项目才应列出。用临时快捷方式验证点击取消、重新安装和回收前复查。

## 实机右键与壁纸

使用 MinGW-w64 编译测试程序。它通过 Windows 桌面视图的 IContextMenu 读取传统右键菜单，按名称精确匹配栖格命令。仅指定 --list 时不执行命令。

~~~powershell
g++.exe -std=c++17 -municode -m64 -O2 -static tests\desktop-menu-060.cpp -lshell32 -lole32 -luuid -loleaut32 -luser32 -o .build\virtual064\desktop-menu-060.exe
.\.build\virtual064\desktop-menu-060.exe --list
~~~

先备份用户配置和重要文件。后续操作会切换真实桌面显示状态。可在桌面空白处右键选“显示更多选项”，也可给上述测试程序指定对应的参数。每步等界面稳定后再检查。

| 起始状态 | 操作 | 应观察到的状态 |
|---|---|---|
| 未启动 | --toggle-organize | 格子恢复，仅显示未入格的系统图标 |
| 正常整理 | --clean | 格子和桌面图标均隐藏，任务栏保留 |
| 纯净模式 | --clean | 格子和未入格图标恢复 |
| 正常整理 | --toggle-organize | 程序退出，原生图标全部恢复 |
| 未启动 | --clean | 直接进入纯净模式 |
| 纯净模式 | --toggle-organize | 程序退出，原生图标全部恢复 |
| 未启动 | --toggle-organize | 恢复并保持正常整理 |

用 tests/wall-hits.ps1 的 before 和 after 快照比较两次都露出的桌面点。需要分别确认格子边界、任务栏和其他应用窗口。纯净模式下栖格不应占用任何桌面采样点。快照只反映窗口命中情况。实际交互需另用 Wallpaper Engine 的交互式壁纸复核点击、拖动和悬停。

## 多屏与资源

分别在双屏和单屏摆放格子。每次切换后等待显示器稳定，再核对重接时恢复的格子位置和大小。分组和标签页应跨屏幕组合共用。模拟测试不能替代真实热插拔。

资源采样应固定显示器、图标数量、折叠状态、运行时长和采样窗口。收起格子后等至少 8 秒，分别记录工作集、专用内存和 CPU。短时观测仅作参考。

## 0.6.1 右键响应对照

在同一台双屏 Windows 电脑上，保持相同布局、图标数量与任务栏选项。计时从 Windows 桌面菜单执行命令开始，到格子可见数量和系统图标数量都符合预期为止。设置中心从启动参数 --settings 发出开始，到窗口可见为止。轮询间隔约 4 毫秒。结果不包含手动展开菜单的时间，也不衡量最后一帧绘制。

| 操作 | 0.6.0 | 0.6.1 | 统计方式 |
|---|---:|---:|---|
| 从退出状态启动，全部格子可见 | 900 ms | 788 ms | 同一流程各一次 |
| 启动后，图标整理完成 | 1,337 ms | 1,152 ms | 与上一行同一起点 |
| 退出后，系统图标恢复 | 239–246 ms | 158–188 ms | 各两次范围 |
| 开启纯净模式 | 127 ms | 109 ms | 各三次中位数 |
| 从纯净模式恢复整理 | 123 ms | 83 ms | 各三次中位数 |
| 已运行时打开设置中心 | 84 ms | 52 ms | 各三次中位数 |

启动样本使用已登录的 Windows 会话，未重启电脑。实际耗时会随资源管理器负载、磁盘缓存和当前文件类型变化。此轮只测了 Windows 桌面命中区域，未运行 Wallpaper Engine。
