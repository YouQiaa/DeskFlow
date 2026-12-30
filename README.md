# DeskFlow
按一次热键，DeskFlow 把你现在的桌面保存成一个命名场景。隔天、重启后、或者换了显示器，再按一次：窗口回到原来的屏幕、位置、大小和层叠顺序，没打开的应用自动启动，文件夹、网址、终端目录这些上下文也一并回来。 DeskFlow 存的是一份「可重建的描述」，不是冻结的进程。场景是极小的 JSON 文件，跨重启、跨分辨率缩放，还能导出分享。 它不是虚拟桌面（重启就没了），也不是窗口平铺工具（只管摆位置）。DeskFlow 记住的是你的布局和你的内容。
<p align="center">
  <img src="assets/deskflow-icon.png" width="120" alt="DeskFlow icon" />
</p>

<h1 align="center">DeskFlow</h1>

<p align="center">
  <strong>A time machine for your Windows desktop workspace.</strong><br />
  Save your whole desktop as a named scene, restore it with one hotkey.
</p>

<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a>
</p>

---

Press a hotkey and DeskFlow saves your current desktop as a named scene. Tomorrow, after a reboot, or on a different monitor setup, press it again: windows return to their original screen, position, size, and stacking order, apps that aren't running are launched automatically, and context like folders, URLs, and terminal directories comes back with them.

DeskFlow stores a *rebuildable description* of your workspace, not frozen processes. Scenes are tiny JSON files, survive restarts, scale across display resolutions, and can be exported and shared.

It is not a virtual-desktop replacement (those vanish on reboot) and not a tiling window manager (those only arrange windows). DeskFlow remembers *your* layout and *your* content.

## Features

- **Scene snapshots** — window position, size, Z-order, minimized/maximized state, and monitor, stored as fractions of the monitor work area so layouts scale proportionally across resolutions.
- **Fuzzy restore** — windows are matched by executable, window class, and title fingerprint, so restarts and changing titles (documents, chat windows, Steam) still match the right window.
- **Auto-launch** — apps in the scene that aren't running are started and placed; tray-hidden windows (e.g. WeChat, Steam) are found and brought back.
- **Context capture** — Explorer folders, browser URL + all tab titles, terminal working directory, and dev-tool launch arguments (Visual Studio solution, VS Code folder, JetBrains IDEs, Notepad++). Suspected secrets in command lines are stripped before saving.
- **Virtual desktops** — windows return to their original virtual desktop when it still exists.
- **Quick-switch panel** — `Ctrl+Alt+Space` summons a keyboard-first panel that hides on focus loss; `Ctrl+Alt+1` … `Ctrl+Alt+9` restore the first nine scenes directly.
- **Scene management** — search by scene, window, app, path, URL, or tab title; pin favorites; per-scene version history (last 10); recycle bin; restore-completeness indicator; JSON import/export.
- **Automation** — optional auto-snapshot every 30 minutes (keeps the latest 5) and start-on-login.
- **Borderless rounded UI** — no system title bar; caption controls are integrated into the card. PerMonitorV2 high-DPI aware.
- **Private by design** — everything is stored locally in `%AppData%\DeskFlow\scenes.json`. No network, no telemetry, no account.

## Download

Grab the latest build from the [Releases](../../releases) page:

- **Full version** (~64 MB) — self-contained, just unzip and run `DeskFlow.exe`. Recommended for most users.
- **Lite version** (~300 KB) — requires the [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0). Extract the whole folder, not just the exe.

Requirements: Windows 10 / 11, 64-bit. No installation.

> **SmartScreen note:** current builds are not code-signed yet, so Windows may show "Windows protected your PC" on first launch. Click **More info → Run anyway**. Signing is on the roadmap.

Upgrading? Exit the old version from the tray icon first (DeskFlow is single-instance). Your scenes are preserved across versions.

## Quick start

1. Arrange your windows the way you like them (e.g. a "Coding" layout: editor, terminal, browser).
2. Press `Ctrl+Alt+Space`, click **Save current scene**, give it a name.
3. Later, press `Ctrl+Alt+Space` and click the scene card — or press `Ctrl+Alt+1` … `Ctrl+Alt+9` to restore directly.

Panel shortcuts: `Ctrl+K` search, arrow keys / `Tab` to select, `Enter` apply, `Del` delete, `Esc` close. Closing the panel sends DeskFlow to the tray; quit from the tray icon's right-click menu.

Right-click any scene card for: apply, update to current desktop, pin, version history, rename, export, delete.

## Limits

Deliberate caps keep behavior predictable:

| Item | Limit | Notes |
| --- | --- | --- |
| Hotkey scenes | First 9 | `Ctrl+Alt+1` … `Ctrl+Alt+9`, in panel order (pinned first) |
| Scene versions | 10 per scene | Older versions are pruned automatically |
| Auto-snapshots | Latest 5 | One every 30 minutes when enabled |
| Browser tab titles | 50 per window | Extra tabs aren't recorded; current URL restore is unaffected |
| App launch wait | ~15 seconds | Slower apps are reported by name as "not found" |
| Scene count | No hard limit | Dozens of scenes work fine; search keeps them manageable |
| Windows per scene | No hard limit | More windows = slower restore; dozens are fine |

Known boundaries:

- **Elevated windows** — a non-elevated DeskFlow cannot move windows of apps running as administrator (Windows security). They are skipped and reported by name. Run DeskFlow as administrator if you need to restore them.
- **Browser tabs** — the current URL of each browser window is restored and all tab titles are recorded/searchable, but restoring every tab's URL is not possible through browser APIs today.
- **Virtual desktops** — uses an undocumented Windows interface; a major Windows update may require an adaptation release. If the desktop was deleted, windows land on the current one.
- **Hotkey conflicts** — if `Ctrl+Alt+Space` / `Ctrl+Alt+1..9` are taken by another app, registration fails and the panel remains available from the tray. Custom hotkeys are planned.
- **No cloud sync** — by design. Your desktop data should not pass through anyone's server. Use import/export, or keep the scene file in your own synced folder.
- **Windows only** — Windows 10 / 11 x64. No macOS/Linux version planned.

## Troubleshooting

**A scene reports an app as "not found".**
The message names the app. Common causes: the app starts slower than the wait limit, runs elevated, or was uninstalled/moved. Update DeskFlow and re-save the scene once. Still stuck? `%AppData%\DeskFlow\restore.log` contains the full matching trace — attach it to an issue.

**Steam doesn't restore.**
Steam's main window lives under a child process (`steamwebhelper.exe`), which broke early versions. Fixed since v0.2.3: Steam is recognized and relaunched correctly whether it's in the tray or fully exited. Re-saving old scenes once gives the best result.

**Hotkey does nothing.**
Check the tray for the DeskFlow icon. No icon = not running. Icon present = another app likely owns the hotkey; the tray icon opens the panel too.

**Different monitor / resolution?**
Positions are stored relative to each monitor's work area and scale proportionally. With fewer monitors, windows land on the closest available screen.

## Build from source

Requirements: Visual Studio 2022 with the ".NET desktop development" workload, or the .NET 8 SDK.

```powershell
git clone <this-repo>
cd DeskFlow
dotnet run --project tests/DeskFlow.Core.Tests   # core logic tests
dotnet publish src/DeskFlow -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

Or open `DeskFlow.sln` in Visual Studio and press F5.

Project layout:

- `src/DeskFlow` — WPF UI, Win32/COM adapters, context capture
- `src/DeskFlow.Core` — platform-independent models, window matching, geometry, storage
- `tests/DeskFlow.Core.Tests` — zero-dependency core tests

## Privacy

All data stays on your machine: scenes in `%AppData%\DeskFlow\scenes.json`, restore log next to it. DeskFlow makes no network requests. Scene files contain window titles, executable paths, folder paths, and URLs — review them before sharing an exported scene.

## Contributing

Issues and pull requests are welcome. For bug reports, please include your Windows version, DeskFlow version, steps to reproduce, and the relevant part of `%AppData%\DeskFlow\restore.log`. Requests for context-capture support for specific apps are especially welcome — those adapters are added one app at a time, and your request tells me which one to do next.

## License

[MIT](LICENSE)
[DeskFlow-README-zh-CN.md](https://github.com/user-attachments/files/36995078/DeskFlow-README-zh-CN.md)
<p align="center">
  <img src="assets/deskflow-icon.png" width="120" alt="DeskFlow 图标" />
</p>

<h1 align="center">DeskFlow</h1>

<p align="center">
  <strong>Windows 桌面工作区的时光机。</strong><br />
  把整个桌面存成命名场景，一个热键一键恢复。
</p>

<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a>
</p>

---

按一次热键，DeskFlow 把你现在的桌面保存成一个命名场景。隔天、重启后、或者换了显示器，再按一次：窗口回到原来的屏幕、位置、大小和层叠顺序，没打开的应用自动启动，文件夹、网址、终端目录这些上下文也一并回来。

DeskFlow 存的是一份「可重建的描述」，不是冻结的进程。场景是极小的 JSON 文件，跨重启、跨分辨率缩放，还能导出分享。

它不是虚拟桌面（重启就没了），也不是窗口平铺工具（只管摆位置）。DeskFlow 记住的是*你的*布局和*你的*内容。

## 功能

- **场景快照**：窗口位置、大小、层叠顺序、最小化/最大化状态、所属显示器，坐标按显示器工作区比例存储，换分辨率等比缩放。
- **模糊恢复**：按程序、窗口类名、标题指纹打分匹配，应用重启、标题变化（文档、聊天窗口、Steam）也能认出同一个窗口。
- **自动启动**：场景里没打开的应用会启动并摆回原位；藏在托盘里的窗口（微信、Steam 等）也能找回唤出。
- **上下文捕获**：资源管理器文件夹、浏览器当前网址与全部标签页标题、终端工作目录、开发工具启动参数（Visual Studio 解决方案、VS Code 文件夹、JetBrains 系列、Notepad++）。命令行里疑似密钥的参数保存时会被剔除。
- **虚拟桌面**：窗口尽量回到原来的虚拟桌面（桌面还在时）。
- **快速切换面板**：`Ctrl+Alt+Space` 唤出，键盘优先，失焦自动隐藏；`Ctrl+Alt+1` … `Ctrl+Alt+9` 直接恢复前 9 个场景。
- **场景管理**：按场景、窗口、应用、路径、网址、标签页标题搜索；置顶；每场景 10 版历史；回收站；还原度提示；JSON 导入导出。
- **自动化**：可选每 30 分钟自动快照（保留最近 5 份）、开机自启。
- **无边框圆角界面**：没有系统标题栏，窗口控制按钮与卡片一体；PerMonitorV2 高 DPI 支持。
- **隐私优先**：数据全部存在本地 `%AppData%\DeskFlow\scenes.json`，不联网、不收集、无账号。

## 下载

在 [Releases](../../releases) 页面获取最新版本：

- **完整版**（约 64MB）：自包含，解压双击 `DeskFlow.exe` 就能用，推荐大多数人。
- **小文件版**（约 300KB）：需要先装 [.NET 8 桌面运行时（x64）](https://dotnet.microsoft.com/download/dotnet/8.0)。请把整个文件夹解压，不要只拿 exe。

系统要求：Windows 10 / 11，64 位。免安装。

> **SmartScreen 提示**：目前的发布包尚未做代码签名，首次打开 Windows 可能提示「Windows 已保护你的电脑」，点「更多信息」→「仍要运行」即可。签名已在计划中。

升级时请先右键托盘图标退出旧版（DeskFlow 单实例运行），场景数据跨版本保留。

## 快速上手

1. 把窗口摆成你喜欢的样子（比如「编码模式」：编辑器、终端、浏览器各就各位）。
2. 按 `Ctrl+Alt+Space`，点「保存当前场景」，起个名字。
3. 以后按 `Ctrl+Alt+Space` 点场景卡片，或直接按 `Ctrl+Alt+1` … `Ctrl+Alt+9` 恢复。

面板快捷键：`Ctrl+K` 搜索，方向键 / `Tab` 选择，`Enter` 应用，`Del` 删除，`Esc` 关闭。关闭面板只是收进托盘，真正退出请右键托盘图标。

右键场景卡片可以：应用、更新为当前桌面、置顶、历史版本、重命名、导出、删除。

## 上限限制

为了让行为可预期，我设了明确的上限：

| 项目 | 上限 | 说明 |
| --- | --- | --- |
| 热键直达场景 | 前 9 个 | `Ctrl+Alt+1` … `Ctrl+Alt+9`，按面板排序（置顶在前） |
| 场景历史版本 | 每场景 10 版 | 超出后最旧版本自动淘汰 |
| 自动快照 | 最近 5 份 | 开启后每 30 分钟一份 |
| 浏览器标签页标题 | 每窗口 50 个 | 超出的不记录，不影响当前网址恢复 |
| 应用启动等待 | 约 15 秒 | 更慢的应用会报「未找到」并写明名字 |
| 场景数量 | 无硬上限 | 几十个场景没有问题，靠搜索管理 |
| 单场景窗口数 | 无硬上限 | 窗口越多恢复越慢，几十个窗口没问题 |

已知边界：

- **管理员权限窗口**：普通权限的 DeskFlow 移动不了以管理员身份运行的程序窗口（Windows 安全机制），会跳过并报出名字。需要恢复这类窗口，请以管理员身份运行 DeskFlow。
- **浏览器标签页**：每个浏览器窗口的当前网址会恢复，全部标签页标题会记录并可搜索；但逐个标签还原网址受浏览器接口限制，目前做不到。
- **虚拟桌面**：使用 Windows 未公开接口，系统大版本更新后可能需要适配；桌面已被删除时窗口落在当前桌面。
- **热键冲突**：`Ctrl+Alt+Space` / `Ctrl+Alt+1..9` 被其他软件占用时注册会失败，面板仍可从托盘打开。自定义热键在计划中。
- **没有云同步**：这是刻意的。你的桌面数据不该经过任何人的服务器。跨机器请用导入导出，或把场景文件放进你自己的同步目录。
- **仅 Windows**：Windows 10 / 11 x64，暂无 macOS / Linux 版本计划。

## 常见问题

**恢复时提示某个应用「未找到」。**
提示里会写明是哪个应用。常见原因：启动太慢超过等待上限、以管理员身份运行、被卸载或移动了位置。升级到最新版后重新保存一次场景，多数能解决。还不行的话，`%AppData%\DeskFlow\restore.log` 里有完整的匹配记录，提 issue 时请附上。

**Steam 恢复不了。**
Steam 主窗口挂在子进程 `steamwebhelper.exe` 上，早期版本确实栽过跟头。v0.2.3 起已修复：无论 Steam 在托盘里还是完全退出，都能正确唤醒。旧场景更新一次效果最好。

**热键没反应。**
先看托盘有没有 DeskFlow 图标：没有就是没在运行；有图标多半是热键被其他软件占用，点托盘图标也能打开面板。

**换了显示器 / 分辨率？**
位置按显示器工作区比例存储，等比缩放；显示器变少时窗口落在最接近的屏幕上。

## 从源码构建

要求：Visual Studio 2022（.NET 桌面开发工作负载）或 .NET 8 SDK。

```powershell
git clone <this-repo>
cd DeskFlow
dotnet run --project tests/DeskFlow.Core.Tests   # 核心逻辑测试
dotnet publish src/DeskFlow -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

也可以用 Visual Studio 打开 `DeskFlow.sln` 按 F5。

项目结构：

- `src/DeskFlow` — WPF 界面、Win32/COM 适配层、上下文捕获
- `src/DeskFlow.Core` — 平台无关的模型、窗口匹配、几何、存储
- `tests/DeskFlow.Core.Tests` — 零依赖核心测试

## 隐私

所有数据只存在你的电脑上：场景在 `%AppData%\DeskFlow\scenes.json`，恢复日志在同目录。DeskFlow 不发起任何网络请求。场景文件包含窗口标题、程序路径、文件夹路径和网址，分享导出的场景前请先确认内容。

## 参与贡献

欢迎提 issue 和 PR。报 bug 时请附上 Windows 版本、DeskFlow 版本、复现步骤，以及 `%AppData%\DeskFlow\restore.log` 的相关片段。特别欢迎提出希望支持上下文捕获的应用——这类适配是一个一个加的，你提了我才知道先做哪个。

## 许可证

[MIT](LICENSE)
