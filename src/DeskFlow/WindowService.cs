using System.Diagnostics;
using System.IO;
using DeskFlow.Core;
using Microsoft.Win32;

namespace DeskFlow;

public sealed record MonitorInfo(string Device, int Index, RectD WorkArea, bool IsPrimary);

public sealed record LiveWindow(
    IntPtr Handle,
    uint ProcessId,
    string ExePath,
    string ClassName,
    string Title,
    RectD Rect,
    MonitorInfo Monitor,
    WindowStateKind State,
    int ZOrder,
    bool IsVisible);

public sealed record RestoreReport(int Matched, int Launched, int Skipped,
    IReadOnlyList<string> NotFoundTitles);

/// <summary>Captures the desktop into a scene and restores scenes onto it.</summary>
public sealed class WindowService
{
    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
        "NotifyIconOverflowWindow", "Windows.UI.Core.CoreWindow",
    };

    private static readonly HashSet<string> DoNotLaunch = new(StringComparer.OrdinalIgnoreCase)
    {
        "ApplicationFrameHost.exe", "ShellExperienceHost.exe",
        "StartMenuExperienceHost.exe", "SearchHost.exe", "TextInputHost.exe",
    };

    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome.exe", "msedge.exe", "brave.exe", "firefox.exe", "vivaldi.exe", "opera.exe",
    };

    private static readonly HashSet<string> Terminals = new(StringComparer.OrdinalIgnoreCase)
    {
        "WindowsTerminal.exe", "wt.exe", "cmd.exe", "powershell.exe", "pwsh.exe", "conhost.exe",
    };

    private static readonly HashSet<string> CommandLineApps = new(StringComparer.OrdinalIgnoreCase)
    {
        "devenv.exe", "Code.exe", "rider64.exe", "idea64.exe", "webstorm64.exe",
        "pycharm64.exe", "goland64.exe", "clion64.exe", "notepad++.exe",
    };

    public IReadOnlyList<MonitorInfo> Monitors()
    {
        var monitors = new List<MonitorInfo>();
        Win32.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
            (IntPtr hMonitor, IntPtr _, ref Win32.Rect _, IntPtr _) =>
            {
                var info = new Win32.MonitorInfoEx
                {
                    Size = System.Runtime.InteropServices.Marshal.SizeOf<Win32.MonitorInfoEx>(),
                    DeviceName = string.Empty,
                };
                if (Win32.GetMonitorInfo(hMonitor, ref info))
                {
                    monitors.Add(new MonitorInfo(
                        info.DeviceName,
                        monitors.Count,
                        new RectD(info.WorkArea.Left, info.WorkArea.Top,
                            info.WorkArea.Width, info.WorkArea.Height),
                        (info.Flags & 1) != 0));
                }
                return true;
            }, IntPtr.Zero);
        return monitors;
    }

    /// <param name="includeHidden">
    /// Restore matching includes hidden windows (WeChat/QQ minimized to tray)
    /// and cloaked windows (on another virtual desktop), so they can be
    /// brought back instead of reported as "not found".
    /// </param>
    public IReadOnlyList<LiveWindow> Enumerate(bool includeHidden = false)
    {
        var monitors = Monitors();
        var result = new List<LiveWindow>();
        var ownPid = (uint)Environment.ProcessId;
        var zOrder = 0;

        Win32.EnumWindows((hWnd, _) =>
        {
            var currentZ = zOrder++;
            var visible = Win32.IsWindowVisible(hWnd);
            if (!visible && !includeHidden) return true;
            if (visible && Win32.IsCloaked(hWnd) && !includeHidden) return true;

            var className = Win32.WindowClass(hWnd);
            if (ShellClasses.Contains(className)) return true;

            var exStyle = (long)Win32.GetWindowLongPtr(hWnd, Win32.GwlExStyle);
            if ((exStyle & Win32.WsExToolWindow) != 0 && (exStyle & Win32.WsExAppWindow) == 0)
                return true;

            var title = Win32.WindowTitle(hWnd);
            if (string.IsNullOrWhiteSpace(title)) return true;

            Win32.GetWindowThreadProcessId(hWnd, out var pid);
            if (pid == ownPid) return true;

            var (exePath, exePid) = ExePathFor(hWnd, pid, className);
            if (!visible && string.IsNullOrEmpty(exePath)) return true;

            var placement = new Win32.WindowPlacement
            {
                Length = System.Runtime.InteropServices.Marshal.SizeOf<Win32.WindowPlacement>(),
            };
            Win32.GetWindowPlacement(hWnd, ref placement);
            var rect = placement.NormalPosition.Width > 0
                ? placement.NormalPosition
                : (Win32.GetWindowRect(hWnd, out var r) ? r : default);
            if (rect.Width < 40 || rect.Height < 30) return true;

            var monitor = MonitorFor(hWnd, monitors);
            var state = Win32.IsIconic(hWnd) ? WindowStateKind.Minimized
                : Win32.IsZoomed(hWnd) ? WindowStateKind.Maximized
                : WindowStateKind.Normal;

            result.Add(new LiveWindow(
                hWnd, exePid, exePath, className, title,
                new RectD(rect.Left, rect.Top, rect.Width, rect.Height),
                monitor, state, currentZ, visible));
            return true;
        }, IntPtr.Zero);

        return result;
    }

    public Scene Capture(string name)
    {
        var liveWindows = Enumerate();
        var explorerFolders = liveWindows.Any(w =>
                string.Equals(Path.GetFileName(w.ExePath), "explorer.exe", StringComparison.OrdinalIgnoreCase))
            ? ContextCapture.ExplorerFolders()
            : new Dictionary<IntPtr, string>();

        var windows = liveWindows.Select(live =>
        {
            var (relX, relY, relW, relH) = Geometry.ToRelative(live.Rect, live.Monitor.WorkArea);
            var (context, contextValue, tabTitles) = CaptureContext(live, explorerFolders);
            var exePath = live.ExePath;
            if (string.Equals(Path.GetFileName(exePath), "steamwebhelper.exe",
                    StringComparison.OrdinalIgnoreCase))
            {
                var steamExe = SteamExeFromHelperPath(exePath);
                if (steamExe.Length > 0) exePath = steamExe;
            }
            return new WindowSnapshot
            {
                ExePath = exePath,
                ExeName = Path.GetFileName(exePath),
                ClassName = live.ClassName,
                Title = live.Title,
                MonitorDevice = live.Monitor.Device,
                MonitorIndex = live.Monitor.Index,
                RelX = relX,
                RelY = relY,
                RelWidth = relW,
                RelHeight = relH,
                State = live.State,
                ZOrder = live.ZOrder,
                Context = context,
                ContextValue = contextValue,
                TabTitles = tabTitles,
                VirtualDesktopId = ContextCapture.VirtualDesktopId(live.Handle),
            };
        }).ToList();

        return new Scene { Name = name, Windows = windows };
    }

    private static bool IsSteam(WindowSnapshot snapshot) =>
        string.Equals(snapshot.Title, "Steam", StringComparison.OrdinalIgnoreCase)
        || string.Equals(snapshot.ExeName, "steam.exe", StringComparison.OrdinalIgnoreCase)
        || string.Equals(snapshot.ExeName, "steamwebhelper.exe", StringComparison.OrdinalIgnoreCase);

    private static string SteamExeFromHelperPath(string helperPath)
    {
        var dir = Path.GetDirectoryName(helperPath);
        for (var i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++)
        {
            var candidate = Path.Combine(dir, "steam.exe");
            if (File.Exists(candidate)) return candidate;
            dir = Path.GetDirectoryName(dir);
        }
        return string.Empty;
    }

    private static (ContextKind, string, List<string>) CaptureContext(
        LiveWindow live, IReadOnlyDictionary<IntPtr, string> explorerFolders)
    {
        var exeName = Path.GetFileName(live.ExePath);
        try
        {
            if (string.Equals(exeName, "explorer.exe", StringComparison.OrdinalIgnoreCase)
                && explorerFolders.TryGetValue(live.Handle, out var folder))
                return (ContextKind.ExplorerFolder, folder, new List<string>());

            if (Browsers.Contains(exeName))
            {
                var url = ContextCapture.BrowserUrl(live.Handle);
                var tabs = ContextCapture.BrowserTabTitles(live.Handle);
                if (url.Length > 0) return (ContextKind.BrowserUrl, url, tabs);
            }

            if (Terminals.Contains(exeName))
            {
                var cwd = ContextCapture.WorkingDirectory(live.ProcessId);
                if (string.Equals(exeName, "WindowsTerminal.exe", StringComparison.OrdinalIgnoreCase)
                    || cwd.EndsWith("System32", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var child in ContextCapture.ChildProcessIds(live.ProcessId))
                    {
                        var childCwd = ContextCapture.WorkingDirectory(child);
                        if (childCwd.Length > 0
                            && !childCwd.EndsWith("System32", StringComparison.OrdinalIgnoreCase))
                        {
                            cwd = childCwd;
                            break;
                        }
                    }
                }
                if (cwd.Length > 0 && Directory.Exists(cwd))
                    return (ContextKind.WorkingDirectory, cwd, new List<string>());
            }

            if (CommandLineApps.Contains(exeName))
            {
                var arguments = ContextCapture.CommandLineArguments(live.ProcessId);
                if (arguments.Length > 0)
                    return (ContextKind.CommandLine, arguments, new List<string>());
            }
        }
        catch
        {
            // Context is an enhancement; never block capturing a scene.
        }
        return (ContextKind.None, string.Empty, new List<string>());
    }

    public async Task<RestoreReport> RestoreAsync(Scene scene, CancellationToken cancellationToken = default)
    {
        var pairs = Match(scene.Windows, Enumerate(includeHidden: true).ToList());
        var matchedSnapshots = pairs.Select(p => p.Snapshot).ToHashSet();
        var usedHandles = pairs.Select(p => p.Live.Handle).ToHashSet();

        var toLaunch = scene.Windows
            .Where(s => !matchedSnapshots.Contains(s))
            .Where(CanLaunch)
            .Take(12)
            .ToList();

        var launched = 0;
        foreach (var snapshot in toLaunch)
        {
            try
            {
                Process.Start(LaunchStartInfo(snapshot));
                launched++;
            }
            catch
            {
                // A failed launch is reported through the skipped count.
            }
        }

        // Slow apps (VS, WeChat) can take several seconds to show a window;
        // poll and match incrementally instead of one fixed wait.
        for (var attempt = 0; launched > 0 && attempt < 30; attempt++)
        {
            var remaining = scene.Windows.Where(s => !matchedSnapshots.Contains(s)).ToList();
            if (remaining.Count == 0) break;
            await Task.Delay(500, cancellationToken);
            var candidates = Enumerate(includeHidden: true)
                .Where(l => !usedHandles.Contains(l.Handle)).ToList();
            foreach (var pair in Match(remaining, candidates))
            {
                pairs.Add(pair);
                matchedSnapshots.Add(pair.Snapshot);
                usedHandles.Add(pair.Live.Handle);
            }
        }

        foreach (var (snapshot, window) in pairs)
        {
            if (string.IsNullOrEmpty(snapshot.ExePath) && !string.IsNullOrEmpty(window.ExePath))
            {
                snapshot.ExePath = window.ExePath;
                snapshot.ExeName = Path.GetFileName(window.ExePath);
            }
        }

        // Apply bottom-most windows first so the original stacking order returns.
        var monitors = Monitors();
        foreach (var (snapshot, window) in pairs.OrderByDescending(p => p.Snapshot.ZOrder))
            Apply(snapshot, window, monitors);
        foreach (var (snapshot, window) in pairs.OrderByDescending(p => p.Snapshot.ZOrder))
            Win32.BringWindowToTop(window.Handle);

        if (pairs.Count > 0)
        {
            var top = pairs.OrderBy(p => p.Snapshot.ZOrder).First().Live.Handle;
            Win32.SetForegroundWindow(top);
        }

        WriteRestoreLog(scene, pairs, launched);
        var notFound = scene.Windows
            .Where(w => !matchedSnapshots.Contains(w))
            .Select(w => string.IsNullOrWhiteSpace(w.Title) ? w.ExeName : w.Title)
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct()
            .ToList();
        return new RestoreReport(
            Matched: pairs.Count,
            Launched: launched,
            Skipped: scene.Windows.Count - pairs.Count,
            NotFoundTitles: notFound);
    }

    private void WriteRestoreLog(Scene scene,
        List<(WindowSnapshot Snapshot, LiveWindow Live)> pairs, int launched)
    {
        try
        {
            var matched = pairs.Select(p => p.Snapshot).ToHashSet();
            var lines = new List<string>
            {
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Scene '{scene.Name}' launched={launched}",
            };
            foreach (var w in scene.Windows)
                lines.Add($"  {(matched.Contains(w) ? "OK  " : "MISS")} title='{w.Title}' class='{w.ClassName}' exe='{w.ExePath}' context={w.Context}:'{w.ContextValue}'");
            var candidates = Enumerate(includeHidden: true)
                .Where(l => scene.Windows.Any(w => !matched.Contains(w)
                    && string.Equals(l.Title, w.Title, StringComparison.OrdinalIgnoreCase)))
                .Take(10);
            foreach (var c in candidates)
                lines.Add($"  candidate title='{c.Title}' class='{c.ClassName}' exe='{c.ExePath}' visible={c.IsVisible}");
            var logPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DeskFlow", "restore.log");
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            File.AppendAllLines(logPath, lines);
        }
        catch
        {
            // Diagnostics must never break restore.
        }
    }

    private static bool CanLaunch(WindowSnapshot snapshot)
    {
        var exePath = ResolveExePath(snapshot);
        if (exePath.Length == 0) return false;
        var exeName = Path.GetFileName(exePath);
        if (DoNotLaunch.Contains(exeName)) return false;
        // Explorer only launches when we know which folder to open.
        if (string.Equals(exeName, "explorer.exe", StringComparison.OrdinalIgnoreCase))
            return snapshot.Context == ContextKind.ExplorerFolder
                   && Directory.Exists(snapshot.ContextValue);
        return true;
    }

    private static ProcessStartInfo LaunchStartInfo(WindowSnapshot snapshot)
    {
        var exePath = ResolveExePath(snapshot);
        var exeName = Path.GetFileName(exePath);
        var start = new ProcessStartInfo(exePath) { UseShellExecute = true };

        if (string.Equals(exeName, "steam.exe", StringComparison.OrdinalIgnoreCase))
        {
            start.Arguments = "steam://open/main";
            return start;
        }

        switch (snapshot.Context)
        {
            case ContextKind.ExplorerFolder:
                start.Arguments = Quote(snapshot.ContextValue);
                break;
            case ContextKind.BrowserUrl:
                start.Arguments = Quote(snapshot.ContextValue);
                break;
            case ContextKind.CommandLine:
                start.Arguments = snapshot.ContextValue;
                break;
            case ContextKind.WorkingDirectory:
                var cwd = snapshot.ContextValue;
                if (string.Equals(exeName, "WindowsTerminal.exe", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(exeName, "wt.exe", StringComparison.OrdinalIgnoreCase))
                    start.Arguments = $"-d {Quote(cwd)}";
                else if (string.Equals(exeName, "cmd.exe", StringComparison.OrdinalIgnoreCase)
                         || string.Equals(exeName, "conhost.exe", StringComparison.OrdinalIgnoreCase))
                {
                    start.FileName = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
                    start.Arguments = $"/K cd /d {Quote(cwd)}";
                }
                else // powershell / pwsh
                    start.Arguments = $"-NoExit -Command \"Set-Location '{cwd.Replace("'", "''")}'\"";
                break;
        }
        return start;
    }

    private static string Quote(string value) => $"\"{value.Replace("\"", "\\\"")}\"";

    /// <summary>
    /// Finds the executable for a snapshot whose stored path is missing or
    /// stale: registry App Paths, then known locations (Steam in particular,
    /// whose 32-bit process hid its path from older DeskFlow versions).
    /// </summary>
    private static string ResolveExePath(WindowSnapshot snapshot)
    {
        if (IsSteam(snapshot))
        {
            // Launching steamwebhelper.exe directly does nothing; always
            // launch steam.exe and let it open the main window.
            if (string.Equals(snapshot.ExeName, "steamwebhelper.exe", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(snapshot.ExePath))
            {
                var fromHelper = SteamExeFromHelperPath(snapshot.ExePath);
                if (fromHelper.Length > 0) return fromHelper;
            }
            if (string.Equals(snapshot.ExeName, "steam.exe", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(snapshot.ExePath) && File.Exists(snapshot.ExePath))
                return snapshot.ExePath;
            // Fall through to registry / common locations below.
        }
        else if (!string.IsNullOrEmpty(snapshot.ExePath) && File.Exists(snapshot.ExePath))
        {
            return snapshot.ExePath;
        }

        var exeName = IsSteam(snapshot) ? "steam.exe" : snapshot.ExeName;
        if (string.IsNullOrEmpty(exeName)) return string.Empty;

        try
        {
            foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                using var key = hive.OpenSubKey(
                    $@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exeName}");
                if (key?.GetValue(null) is string registered && File.Exists(registered))
                    return registered;
            }

            if (string.Equals(exeName, "steam.exe", StringComparison.OrdinalIgnoreCase))
            {
                using var steamKey = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
                if (steamKey?.GetValue("SteamPath") is string steamPath)
                {
                    var candidate = Path.Combine(steamPath.Replace('/', '\\'), "steam.exe");
                    if (File.Exists(candidate)) return candidate;
                }
                foreach (var root in new[]
                         {
                             Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                             Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                         })
                {
                    var candidate = Path.Combine(root, "Steam", "steam.exe");
                    if (File.Exists(candidate)) return candidate;
                }
            }
        }
        catch
        {
            // Registry access is best-effort.
        }
        return string.Empty;
    }

    private static List<(WindowSnapshot Snapshot, LiveWindow Live)> Match(
        IReadOnlyList<WindowSnapshot> snapshots, IReadOnlyList<LiveWindow> live)
    {
        var explorerFolders = snapshots.Any(s => s.Context == ContextKind.ExplorerFolder)
            ? ContextCapture.ExplorerFolders()
            : new Dictionary<IntPtr, string>();

        string ContextOf(LiveWindow window, WindowSnapshot snapshot) =>
            snapshot.Context == ContextKind.ExplorerFolder
            && explorerFolders.TryGetValue(window.Handle, out var folder)
                ? folder
                : string.Empty;

        var scored = new List<(int Score, WindowSnapshot Snapshot, LiveWindow Live)>();
        foreach (var snapshot in snapshots)
        foreach (var window in live)
        {
            var score = WindowMatching.Score(snapshot, window.ExePath, window.ClassName,
                window.Title, ContextOf(window, snapshot));
            // Old scenes may lack the exe path (32-bit apps like Steam).
            // Steam's window class/title vary between client versions, so
            // accept several identity signals, strongest first.
            {
                var candidateExe = Path.GetFileName(window.ExePath);
                if (IsSteam(snapshot)
                    && (string.Equals(candidateExe, "steam.exe", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(candidateExe, "steamwebhelper.exe", StringComparison.OrdinalIgnoreCase)))
                    score = Math.Max(score, WindowMatching.MatchThreshold + 10);
                var inferredExe = !string.IsNullOrEmpty(snapshot.ExePath)
                    ? string.Empty
                    : !string.IsNullOrEmpty(snapshot.ExeName)
                    ? snapshot.ExeName
                    : string.Equals(snapshot.Title, "Steam", StringComparison.OrdinalIgnoreCase)
                        ? "steam.exe"
                        : string.Empty;
                var exactTitle = string.Equals(snapshot.Title, window.Title, StringComparison.Ordinal);
                if (WindowMatching.ExactClassAndTitle(snapshot, window.ClassName, window.Title))
                    score = Math.Max(score, WindowMatching.MatchThreshold);
                else if (exactTitle && inferredExe.Length > 0
                         && string.Equals(candidateExe, inferredExe, StringComparison.OrdinalIgnoreCase))
                    score = Math.Max(score, WindowMatching.MatchThreshold + 10);
                else if (string.Equals(snapshot.Title, "Steam", StringComparison.OrdinalIgnoreCase)
                         && (string.Equals(candidateExe, "steam.exe", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(candidateExe, "steamwebhelper.exe", StringComparison.OrdinalIgnoreCase)))
                    score = Math.Max(score, WindowMatching.MatchThreshold + 5);
                else if (exactTitle
                         && live.Count(w => string.Equals(w.Title, snapshot.Title, StringComparison.Ordinal)) == 1)
                    score = Math.Max(score, WindowMatching.MatchThreshold);
            }
            // Prefer a visible window over a hidden twin with the same score.
            if (window.IsVisible) score += 1;
            if (score >= WindowMatching.MatchThreshold)
                scored.Add((score, snapshot, window));
        }

        var result = new List<(WindowSnapshot, LiveWindow)>();
        var usedSnapshots = new HashSet<WindowSnapshot>();
        var usedHandles = new HashSet<IntPtr>();
        foreach (var (_, snapshot, window) in scored.OrderByDescending(s => s.Score))
        {
            if (!usedSnapshots.Add(snapshot) || !usedHandles.Add(window.Handle)) continue;
            result.Add((snapshot, window));
        }
        return result;
    }

    private void Apply(WindowSnapshot snapshot, LiveWindow window, IReadOnlyList<MonitorInfo> monitors)
    {
        var handle = window.Handle;
        if (!string.IsNullOrEmpty(snapshot.VirtualDesktopId))
            ContextCapture.MoveToVirtualDesktop(handle, snapshot.VirtualDesktopId);
        if (!window.IsVisible)
            Win32.ShowWindow(handle, Win32.SwShow);

        var monitor = monitors.FirstOrDefault(m =>
                          string.Equals(m.Device, snapshot.MonitorDevice, StringComparison.OrdinalIgnoreCase))
                      ?? monitors.ElementAtOrDefault(Math.Clamp(snapshot.MonitorIndex, 0, Math.Max(0, monitors.Count - 1)))
                      ?? monitors.FirstOrDefault(m => m.IsPrimary);
        if (monitor is null) return;

        var target = Geometry.ToAbsolute(snapshot, monitor.WorkArea);

        if (Win32.IsIconic(handle) || Win32.IsZoomed(handle))
            Win32.ShowWindow(handle, Win32.SwRestore);

        Win32.SetWindowPos(handle, IntPtr.Zero,
            (int)Math.Round(target.X), (int)Math.Round(target.Y),
            (int)Math.Round(target.Width), (int)Math.Round(target.Height),
            Win32.SwpNoActivate | Win32.SwpShowWindow);

        switch (snapshot.State)
        {
            case WindowStateKind.Maximized:
                Win32.ShowWindow(handle, Win32.SwMaximize);
                break;
            case WindowStateKind.Minimized:
                Win32.ShowWindow(handle, Win32.SwMinimize);
                break;
        }
    }

    private MonitorInfo MonitorFor(IntPtr hWnd, IReadOnlyList<MonitorInfo> monitors)
    {
        var handle = Win32.MonitorFromWindow(hWnd, Win32.MonitorDefaultToNearest);
        var info = new Win32.MonitorInfoEx
        {
            Size = System.Runtime.InteropServices.Marshal.SizeOf<Win32.MonitorInfoEx>(),
            DeviceName = string.Empty,
        };
        if (Win32.GetMonitorInfo(handle, ref info))
        {
            var match = monitors.FirstOrDefault(m =>
                string.Equals(m.Device, info.DeviceName, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
            return new MonitorInfo(info.DeviceName, 0,
                new RectD(info.WorkArea.Left, info.WorkArea.Top, info.WorkArea.Width, info.WorkArea.Height),
                (info.Flags & 1) != 0);
        }
        return monitors.FirstOrDefault()
               ?? new MonitorInfo(string.Empty, 0, new RectD(0, 0, 1920, 1080), true);
    }

    private static (string ExePath, uint ProcessId) ExePathFor(IntPtr hWnd, uint pid, string className)
    {
        // Packaged (UWP) apps show a frame window owned by ApplicationFrameHost;
        // the real app window is a child with a different process id.
        if (className == "ApplicationFrameWindow")
        {
            var childPid = 0u;
            Win32.EnumChildWindows(hWnd, (child, _) =>
            {
                Win32.GetWindowThreadProcessId(child, out var candidate);
                if (candidate != pid && candidate != 0)
                {
                    childPid = candidate;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            if (childPid != 0) pid = childPid;
        }

        var path = Win32.ProcessExePath(pid);
        if (path.Length > 0) return (path, pid);
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return (process.MainModule?.FileName ?? string.Empty, pid);
        }
        catch
        {
            // Elevated or system processes may refuse access; geometry still works.
            return (string.Empty, pid);
        }
    }
}
