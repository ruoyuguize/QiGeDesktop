# 栖格桌面 0.4.2 · 换电脑接手

[下载 v0.4.2](https://github.com/ruoyuguize/QiGeDesktop/releases/tag/v0.4.2) · [实机壁纸测试与记录表](HOME-TEST.md) · [使用说明](USAGE.md) · [开发说明](DEVELOPMENT.md) · [测试记录](TESTING.md)

**回家先验证壁纸。** 推荐先使用默认布局和一个临时桌面文件。整个过程不需要开发环境。原电脑的格子布局、文件和快捷方式没有随程序上传。

## 1. 安装和第一次启动

1. 在 Windows 11 x64 电脑上登录有仓库访问权限的 GitHub 账号。打开上方发布页，展开 **Assets**。若显示 404，先核对当前账号能否打开[私有仓库](https://github.com/ruoyuguize/QiGeDesktop)。
2. 下载下表的安装版或便携版，二选一即可。GitHub 自动提供的 `Source code` 是源码。运行成品无需另装 SDK、Node.js 或 Git。
3. 正常退出腾讯桌面整理。若这台电脑装过 0.4.1 完整安装版，先导出布局，再从“设置 → 应用 → 已安装的应用”卸载旧版。正在运行的便携版可右键格子退出。
4. 安装版可选择 `D:\QiGeDesktop` 或其他有写入权限的空文件夹，自选是否创建桌面快捷方式。安装完点“完成”。便携版要把压缩包完整解压到单独目录，双击其中的 `栖格桌面.exe`。
5. 首次运行默认有“常用工具”和“项目资料”两个格子。右键格子打开“设置中心”，在“备份与恢复”页底部确认版本为 0.4.2。平时没有任务栏或托盘图标。安装版也能从开始菜单搜索“栖格桌面”。已运行时再启动一次可进入设置。

| 用途 | GitHub 附件名 | 本地构建的同一文件 |
| --- | --- | --- |
| 推荐安装 | [QiGeDesktop-0.4.2-Setup-x64.exe](https://github.com/ruoyuguize/QiGeDesktop/releases/download/v0.4.2/QiGeDesktop-0.4.2-Setup-x64.exe) | `dist\栖格桌面-0.4.2-安装程序-x64.exe` |
| 便携试用 | [QiGeDesktop-0.4.2-win-x64.zip](https://github.com/ruoyuguize/QiGeDesktop/releases/download/v0.4.2/QiGeDesktop-0.4.2-win-x64.zip) | `栖格桌面-0.4.2-win-x64.zip` |

同一 Windows 用户的安装版与便携版共享一份布局，同一会话只运行一个主实例。若想切换程序目录，请先正常退出正在运行的版本。

### 校验和版本确认

本版尚未进行代码签名。下载 [SHA256SUMS.txt](https://github.com/ruoyuguize/QiGeDesktop/releases/download/v0.4.2/SHA256SUMS.txt) 到程序包所在文件夹，保留附件原名。在该文件夹打开 PowerShell，运行以下命令可核对已下载的包。只下载一种也能检查。出现不一致时，先核对版本和下载来源，重新下载后再检查。

```powershell
$checked = 0
foreach ($line in Get-Content -LiteralPath .\SHA256SUMS.txt) {
    if ($line -notmatch '^([0-9a-f]{64})  (QiGeDesktop-0\.4\.2-(?:Setup-x64\.exe|win-x64\.zip))$') { continue }
    $expected = $Matches[1]
    $file = $Matches[2]
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { continue }
    if ((Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash -ne $expected) { throw "校验不一致 $file" }
    $checked++
    Write-Output "校验通过 $file"
}
if (!$checked) { throw '当前目录没有匹配的 v0.4.2 发布包。' }
```

## 2. 快速试用

| 步骤 | 预期现象 |
| --- | --- |
| 退出栖格，打开原来点不动的 Wallpaper Engine 壁纸，尝试热点和拖动 | 记录没有整理软件时的表现 |
| 启动栖格，在桌面新建一个临时文本文件并拖入普通格子 | 格内可打开。默认去重开启时，原桌面图标消失。在资源管理器中原路径仍存在 |
| 让热点露在格子之间，点击并拖动；再收起格子，点击刚露出的区域 | 空白区域保持可交互，标题、格内文件和按钮留给栖格 |
| 点左上角的锁再拖动标题栏，解锁后再次拖动 | 锁定后不能移动和缩放，仍能操作文件。解锁后恢复移动和对齐 |
| 改名、调色、改变圆角，正常退出后重新运行 | 格子的位置、名称、锁定状态和样式保留 |
| 将临时文件拖回桌面，或右键选“移出格子，保留原件” | 取消分组，原件仍在。确认是刚才的测试文件后再自行清理 |

**要验证 Wallpaper Engine，请保持格子可见并让至少一个桌面文件入格。** 两种包都带 `wallpaper\index.html`，可在 Wallpaper Engine 编辑器里导入并应用。详细计数和对比步骤见[实机测试表](HOME-TEST.md)。独立程序 `壁纸交互测试.exe` 只测试模拟场景。开发机未安装 Wallpaper Engine，真实壁纸、混合缩放多屏和长时间运行均需继续观察。

## 3. 需要原有布局时再迁移

- 在原电脑“设置中心 → 备份与恢复”选择“导出布局”，将 JSON 通过自己的私密渠道传到新电脑。新电脑如果已有分组，**先单独导出一份**，再使用“导入布局”。导入会替换正在使用的布局，导入前的临时备份也会被下一次整理覆盖。
- 布局只记录引用、外观和位置。原文件、快捷方式目标和映射目录需在新电脑上确实可访问。用户名、OneDrive 桌面位置、盘符或软件安装路径变化时，先核对新路径，再从本机重新拖入或重新映射。不要为了清除重复图标删除原文件。
- 导入不会把另一台电脑的开机自启注册表项搬过来。桌面右键菜单和“隐藏桌面上的重复图标”也保留本机当前选择。检查“启动与菜单”“壁纸交互”和显示器排列。
- 不要把整个配置目录复制到另一台电脑。尤其不要复制 `restore-icons.pending`。这个文件属于图标恢复机制，和导出的布局用途不同。仅在原电脑使用过 0.2 版时，还需核实 `%USERPROFILE%\栖格文件` 中可能保留的原件。

## 4. 恢复和排查

| 遇到的现象 | 先做什么 |
| --- | --- |
| 看不到格子 | 从开始菜单打开设置，检查“已暂停”“格子已隐藏”或腾讯桌面整理冲突提示。默认 `Ctrl + Alt + G` 切换显示 |
| 格子里和桌面上同时有同一项目 | 看“桌面概览”是否保留原生图标、去重是否关闭。栖格只保存引用 |
| 开启去重后壁纸点击失效 | 先关去重，保留格子复测。再临时隐藏格子，最后退出栖格。记录在哪一步恢复 |
| 暂时要使用 Windows 框选和多选 | 右键格子选择“恢复原生图标”，或在“备份与恢复”中恢复系统图标 |
| 正常退出后系统图标仍异常 | 检查桌面右键“查看 → 显示桌面图标”。需要排查上次异常退出时，按[开发说明的恢复步骤](DEVELOPMENT.md#调试与恢复)处理，勿手工删除恢复标记 |
| 任务管理器中有两个栖格进程 | 启用图标保护后会有主进程和恢复进程。通过格子右键正常退出，不要单独结束保护进程 |

## 5. 继续开发

使用 PowerShell 7、Git 和 .NET 10 x64 SDK。当前验证过的 SDK 为 10.0.405，默认发布目标为 `net48`。首次构建需要访问 NuGet，制作安装包还会下载并核对 Inno Setup 和简体中文语言文件。仅运行成品不需要这些工具。

在准备放置源码的父目录运行下面的命令。源码目录要与安装目录分开。已有仓库时先检查 `git status`，保留正在进行的修改。复现家里试用的版本可从标签建立新分支。

```powershell
git clone https://github.com/ruoyuguize/QiGeDesktop.git
Set-Location .\QiGeDesktop
git switch -c home-test-042 v0.4.2
git status --short --branch
dotnet --list-sdks
.\build.ps1 -Installer -Zip
.\tests\verify.ps1
```

- 精简程序在 `.build\compact\栖格桌面`，安装包在 `dist`，便携 ZIP 在仓库根目录。仅调试时可以运行 `.\build.ps1`，省去安装包编译。
- `.build\qa\verification.txt` 末行应为 `failures=0`。开发机两块屏幕共 115 项，单屏数量会不同。运行时让测试窗口保持可见。安装测试 `.\tests\installer.ps1` 会安装并卸载独立测试应用，真实桌面切换测试另见[测试说明](TESTING.md)。
- 两个常见入口是 [VirtualDesktop.cs](../src/VirtualDesktop.cs) 的桌面替换和窗口层级，以及 [TileWindow.cs](../src/TileWindow.cs) 的命中、收起和拖动。进一步定位见[开发说明](DEVELOPMENT.md)。
- 继续保持文件原位、图标可恢复、空白区直达壁纸三个约束。不要引入全屏透明窗口或全局鼠标钩子。新增检查优先放入 `Checks.cs` 或 `WallpaperChecks.cs`。不要提交个人布局、日志和包含真实文件名的截图。

### 给下一次开发会话的说明

```text
当前基线为私有仓库 ruoyuguize/QiGeDesktop 的 v0.4.2。先看 git status、docs/HANDOFF.md、docs/HOME-TEST.md 和 docs/TESTING.md。
首要目标是在格子可见、桌面文件已入格、去重开启的情况下保留 Wallpaper Engine 的空白区交互。
请先按我的实机反馈复现，再区分格子窗口、未分组图标窗口和壁纸自身的问题。
保留虚拟分组、独立小窗口、正常退出和异常恢复。修改后重新构建并运行独立测试，分别报告模拟和真实壁纸结果。
```
