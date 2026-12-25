# 栖格桌面 · QiGe Desktop

把 Windows 桌面上的文件、文件夹和快捷方式拖进可收起的格子。格子只保存路径，原件留在原目录。格子之间的空白区域留给桌面和交互壁纸。

**[下载 v0.4.2 精简版](https://github.com/ruoyuguize/QiGeDesktop/releases/tag/v0.4.2)**　·　[换电脑接手](docs/HANDOFF.md)　·　[实测 Wallpaper Engine](docs/HOME-TEST.md)　·　[使用说明](docs/USAGE.md)　·　[开发说明](docs/DEVELOPMENT.md)

首次在另一台电脑上试用，请登录有权限的 GitHub 账号，在上方发布页的 **Assets** 中任选一个文件。只想试壁纸交互时不用编译，也不用迁移原电脑的布局。

| 需要 | 下载 | 下一步 |
| --- | --- | --- |
| 日常使用，支持开始菜单搜索 | [安装版 EXE · 2.63 MiB](https://github.com/ruoyuguize/QiGeDesktop/releases/download/v0.4.2/QiGeDesktop-0.4.2-Setup-x64.exe) | 选择可写目录和是否创建桌面快捷方式 |
| 免安装试用 | [便携版 ZIP · 748 KiB](https://github.com/ruoyuguize/QiGeDesktop/releases/download/v0.4.2/QiGeDesktop-0.4.2-win-x64.zip) | 完整解压，运行 `栖格桌面.exe` |
| 核对文件完整性 | [SHA256SUMS.txt](https://github.com/ruoyuguize/QiGeDesktop/releases/download/v0.4.2/SHA256SUMS.txt) | 参见[校验和版本确认](docs/HANDOFF.md#校验和版本确认) |

![独立壁纸测试窗口中，左侧格子展开，右侧格子收起，中央光球用于测试点击和拖动](docs/images/wallpaper-lab.png)

*图为内置壁纸交互测试窗口。无需安装 Wallpaper Engine 即可运行，真实壁纸兼容性仍待实测。*

## 开始使用

适用于 Windows 11 x64。精简版使用系统自带的 .NET Framework 4.8 或更高版本，其余依赖随包提供。无需另装 .NET 10。当前版本未签名。

**如果已经安装 0.4.1 完整版**，请先在 Windows 的“已安装的应用”中卸载旧版。布局、分组和原文件会保留。

1. 安装后按 Windows 键搜索“栖格桌面”即可打开设置中心。发布页的两个程序包与本地构建的中文文件名一一对应，详见[换电脑接手](docs/HANDOFF.md)。
2. 想先试试壁纸交互，可运行 `壁纸交互测试.exe`，点击或拖动光球，收起格子后再次点击原内容区。此窗口只统计模拟场景中的事件。
3. 退出其他桌面整理工具，运行 `栖格桌面.exe`。将文件拖入格子，跨格拖动可改变分组，拖回桌面空白处可解除分组。
4. 右键格子可进入设置中心或退出。日常运行不显示任务栏和托盘图标。再次启动程序也能打开设置中心。

## 常用操作

| 想做什么 | 操作 |
| --- | --- |
| 整齐排列格子 | 拖动标题栏，靠近边缘或中心线时自动吸附。按住 `Alt` 可自由移动 |
| 固定格子 | 点击左上角的锁，禁止移动和缩放。再次点击解锁。锁定不影响文件拖放 |
| 改名和调整外观 | 单击居中的标题改名。右键选择“格子外观…”调整颜色、透明度和圆角 |
| 调整展开速度 | 在“壁纸交互”中选择立即展开或设置悬停延时，默认 60 毫秒 |
| 分类和查找 | 先预览分类规则再应用，支持只读映射文件夹和按名称查找 |
| 临时还原桌面 | 默认按 `Ctrl + Alt + G` 隐藏格子并恢复系统图标，再按一次返回 |
| 开机自启 | 在“启动与菜单”中开启，默认关闭 |

<details>
<summary>查看格子外观和自动对齐设置</summary>

![格子外观设置，包括实时预览、配色、透明度和圆角滑条](docs/images/appearance.png)

![格子与图标设置，包括自动对齐、映射目录和分类预览](docs/images/alignment.png)

</details>

## 图标显示与恢复

默认开启“隐藏桌面上的重复图标”。桌面项目入格后，栖格临时隐藏整套原生图标，在原位置用独立小窗口显示未分组项目。需要原生框选、多选或完整的资源管理器菜单时，右键格子选“恢复原生图标”。格内引用仍保留，**不要为消除重复显示而删除原件**。

正常退出会还原系统图标。意外退出后，保护进程和下次启动会尝试恢复。布局保存在 `%USERPROFILE%\.QiGeDesktop`。从 0.2 版升级时请保留 `%USERPROFILE%\栖格文件`，其中可能存有原件。详见[升级与恢复说明](docs/USAGE.md)。

## 壁纸交互与验证范围

格子和图标分别使用小窗口，不铺设全屏透明层，不安装全局鼠标钩子。展开的格子内部和图标区域接收栖格操作。格间空白、透明圆角及收起后露出的区域应留给桌面。

独立测试程序可检查格子周围的点击区域和模拟拖动。真实 Wallpaper Engine 交互仍待实机验收。仓库附带[网页壁纸样例](wallpaper/index.html)和[测试记录与实机验收清单](docs/TESTING.md)。

## 从源码构建

开发者需要 Windows 11 x64、.NET 10 x64 SDK 和 PowerShell 7。首次构建需联网还原 NuGet 依赖并下载安装包编译工具。在仓库根目录运行以下命令，程序文件写入 `.build/compact/栖格桌面/`，安装包写入 `dist/`，精简便携 ZIP 写入仓库根目录。

```powershell
.\build.ps1 -Installer -Zip
.\tests\verify.ps1
```

- 只有需要自带 .NET 10 运行库的便携包时，才运行 `.\build.ps1 -FullRuntime -Stage -Zip`。
- [开发说明](docs/DEVELOPMENT.md)涵盖 WPF 窗口、Windows Shell 接口、布局存储、图标保护与发布打包。
- [测试说明](docs/TESTING.md)列出独立窗口测试、临时桌面测试与 Wallpaper Engine 实机验收步骤。
- [版本记录](CHANGELOG.md)列出本版变化和已知限制。
