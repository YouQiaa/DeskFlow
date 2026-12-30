# DeskFlow
按一次热键，DeskFlow 把你现在的桌面保存成一个命名场景。隔天、重启后、或者换了显示器，再按一次：窗口回到原来的屏幕、位置、大小和层叠顺序，没打开的应用自动启动，文件夹、网址、终端目录这些上下文也一并回来。 DeskFlow 存的是一份「可重建的描述」，不是冻结的进程。场景是极小的 JSON 文件，跨重启、跨分辨率缩放，还能导出分享。 它不是虚拟桌面（重启就没了），也不是窗口平铺工具（只管摆位置）。DeskFlow 记住的是你的布局和你的内容。
[DeskFlow-README-EN.md](https://github.com/user-attachments/files/36995163/DeskFlow-README-EN.md)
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
