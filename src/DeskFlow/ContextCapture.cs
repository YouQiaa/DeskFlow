using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace DeskFlow;

/// <summary>
/// Captures in-app context that a window title alone cannot restore:
/// Explorer folder, browser address, terminal working directory and
/// dev-tool command lines (VS solution, VS Code folder, …).
/// Everything is best-effort: any failure returns empty and restore falls
/// back to plain layout matching.
/// </summary>
public static partial class ContextCapture
{
    // ---------- Explorer folder via Shell COM ----------
    public static IReadOnlyDictionary<IntPtr, string> ExplorerFolders()
    {
        var result = new Dictionary<IntPtr, string>();
        object? shell = null;
        try
        {
            var type = Type.GetTypeFromProgID("Shell.Application");
            if (type is null) return result;
            shell = Activator.CreateInstance(type);
            if (shell is null) return result;
            dynamic windows = ((dynamic)shell).Windows();
            foreach (dynamic window in windows)
            {
                try
                {
                    var hwnd = new IntPtr(Convert.ToInt64(window.HWND));
                    string? path = window.Document?.Folder?.Self?.Path;
                    if (!string.IsNullOrEmpty(path))
                        result[hwnd] = path;
                }
                catch
                {
                    // Some shell windows have no Document; skip them.
                }
            }
        }
        catch
        {
            // COM unavailable: context capture is optional.
        }
        finally
        {
            if (shell is not null && Marshal.IsComObject(shell))
                Marshal.ReleaseComObject(shell);
        }
        return result;
    }

    // ---------- Browser address via UI Automation ----------
    public static string BrowserUrl(IntPtr handle)
    {
        try
        {
            var root = AutomationElement.FromHandle(handle);
            var edits = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
            for (var i = 0; i < Math.Min(edits.Count, 30); i++)
            {
                if (!edits[i].TryGetCurrentPattern(ValuePattern.Pattern, out var pattern))
                    continue;
                var value = ((ValuePattern)pattern).Current.Value?.Trim() ?? string.Empty;
                if (LooksLikeUrl(value))
                    return value.Contains("://") ? value : "https://" + value;
            }
        }
        catch
        {
            // UIA can fail on busy or elevated windows; fall back to title only.
        }
        return string.Empty;
    }

    /// <summary>All open tab titles in a browser window (UI Automation).</summary>
    public static List<string> BrowserTabTitles(IntPtr handle)
    {
        var titles = new List<string>();
        try
        {
            var root = AutomationElement.FromHandle(handle);
            var tabs = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
            for (var i = 0; i < Math.Min(tabs.Count, 50); i++)
            {
                var name = tabs[i].Current.Name?.Trim();
                if (!string.IsNullOrEmpty(name) && !titles.Contains(name))
                    titles.Add(name);
            }
        }
        catch
        {
            // Optional context.
        }
        return titles;
    }

    private static bool LooksLikeUrl(string value) =>
        value.Length is > 3 and < 2048
        && !value.Contains(' ')
        && (value.Contains("://") || (value.Contains('.') && !value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)));

    // ---------- Dev-tool command line via WMI ----------
    public static string CommandLineArguments(uint processId)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                $"SELECT CommandLine FROM Win32_Process WHERE ProcessId = {processId}");
            foreach (var item in searcher.Get())
            {
                var commandLine = item["CommandLine"] as string;
                if (string.IsNullOrWhiteSpace(commandLine)) return string.Empty;
                return Sanitize(StripExecutable(commandLine.Trim()));
            }
        }
        catch
        {
            // WMI unavailable or access denied.
        }
        return string.Empty;
    }

    private static string StripExecutable(string commandLine)
    {
        if (commandLine.StartsWith('"'))
        {
            var end = commandLine.IndexOf('"', 1);
            return end >= 0 ? commandLine[(end + 1)..].Trim() : string.Empty;
        }
        var exeEnd = commandLine.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exeEnd >= 0 ? commandLine[(exeEnd + 4)..].Trim() : string.Empty;
    }

    private static string Sanitize(string arguments) =>
        SecretRegex().Replace(arguments, string.Empty).Trim();

    [GeneratedRegex(@"(?i)--?(token|password|passwd|secret|api[-_]?key|access[-_]?key)(=|\s+)\S+")]
    private static partial Regex SecretRegex();

    // ---------- Child processes (Windows Terminal shells) ----------
    public static IReadOnlyList<uint> ChildProcessIds(uint processId)
    {
        var result = new List<uint>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                $"SELECT ProcessId FROM Win32_Process WHERE ParentProcessId = {processId}");
            foreach (var item in searcher.Get())
                if (item["ProcessId"] is uint child)
                    result.Add(child);
        }
        catch
        {
            // Optional.
        }
        return result;
    }

    // ---------- Process working directory via PEB ----------
    public static string WorkingDirectory(uint processId)
    {
        if (IntPtr.Size != 8) return string.Empty;
        var process = OpenProcess(0x0400 | 0x0010, false, processId);
        if (process == IntPtr.Zero) return string.Empty;
        try
        {
            var info = new ProcessBasicInformation();
            if (NtQueryInformationProcess(process, 0, ref info,
                    Marshal.SizeOf<ProcessBasicInformation>(), out _) != 0)
                return string.Empty;

            // PEB.ProcessParameters at +0x20, RTL_USER_PROCESS_PARAMETERS.CurrentDirectory at +0x38.
            if (!ReadPointer(process, info.PebBaseAddress + 0x20, out var parameters))
                return string.Empty;
            var currentDirectory = parameters + 0x38;
            if (!ReadBytes(process, currentDirectory, 16, out var unicodeString))
                return string.Empty;
            var length = BitConverter.ToUInt16(unicodeString, 0);
            var buffer = new IntPtr(BitConverter.ToInt64(unicodeString, 8));
            if (length == 0 || buffer == IntPtr.Zero) return string.Empty;
            if (!ReadBytes(process, buffer, length, out var bytes)) return string.Empty;
            return Encoding.Unicode.GetString(bytes).TrimEnd('\\');
        }
        catch
        {
            return string.Empty;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static bool ReadPointer(IntPtr process, IntPtr address, out IntPtr value)
    {
        value = IntPtr.Zero;
        if (!ReadBytes(process, address, 8, out var bytes)) return false;
        value = new IntPtr(BitConverter.ToInt64(bytes, 0));
        return value != IntPtr.Zero;
    }

    private static bool ReadBytes(IntPtr process, IntPtr address, int count, out byte[] bytes)
    {
        bytes = new byte[count];
        return ReadProcessMemory(process, address, bytes, count, out var read) && read == count;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessBasicInformation
    {
        public IntPtr Reserved1;
        public IntPtr PebBaseAddress;
        public IntPtr Reserved2_0;
        public IntPtr Reserved2_1;
        public IntPtr UniqueProcessId;
        public IntPtr Reserved3;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr process, IntPtr address,
        byte[] buffer, int size, out int bytesRead);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int infoClass,
        ref ProcessBasicInformation info, int size, out int returnLength);

    // ---------- Virtual desktop via IVirtualDesktopManager ----------
    private static IVirtualDesktopManager? _virtualDesktopManager;
    private static bool _virtualDesktopProbed;

    private static IVirtualDesktopManager? VirtualDesktopManager
    {
        get
        {
            if (_virtualDesktopProbed) return _virtualDesktopManager;
            _virtualDesktopProbed = true;
            try
            {
                var type = Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A"));
                _virtualDesktopManager = type is null
                    ? null
                    : Activator.CreateInstance(type) as IVirtualDesktopManager;
            }
            catch
            {
                _virtualDesktopManager = null;
            }
            return _virtualDesktopManager;
        }
    }

    public static string VirtualDesktopId(IntPtr handle)
    {
        try
        {
            if (VirtualDesktopManager is { } manager
                && manager.GetWindowDesktopId(handle, out var id) == 0
                && id != Guid.Empty)
                return id.ToString();
        }
        catch
        {
            // Optional enhancement only.
        }
        return string.Empty;
    }

    public static bool MoveToVirtualDesktop(IntPtr handle, string desktopId)
    {
        try
        {
            if (VirtualDesktopManager is { } manager
                && Guid.TryParse(desktopId, out var id)
                && id != Guid.Empty)
                return manager.MoveWindowToDesktop(handle, ref id) == 0;
        }
        catch
        {
            // Desktop may no longer exist; window stays where it is.
        }
        return false;
    }

    [ComImport]
    [Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        [PreserveSig]
        int IsWindowOnCurrentVirtualDesktop(IntPtr topLevelWindow, [MarshalAs(UnmanagedType.Bool)] out bool onCurrentDesktop);

        [PreserveSig]
        int GetWindowDesktopId(IntPtr topLevelWindow, out Guid desktopId);

        [PreserveSig]
        int MoveWindowToDesktop(IntPtr topLevelWindow, ref Guid desktopId);
    }
}
