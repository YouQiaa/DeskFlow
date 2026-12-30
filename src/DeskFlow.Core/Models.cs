namespace DeskFlow.Core;

public enum WindowStateKind
{
    Normal,
    Minimized,
    Maximized,
}

/// <summary>What kind of in-app context was captured for a window, so restore
/// can reopen the same folder / page / solution instead of a blank app.</summary>
public enum ContextKind
{
    None,
    ExplorerFolder,
    BrowserUrl,
    WorkingDirectory,
    CommandLine,
}

/// <summary>One window as captured in a scene. Geometry is stored relative to
/// the monitor work area so a scene survives resolution changes.</summary>
public sealed class WindowSnapshot
{
    public string ExePath { get; set; } = string.Empty;
    public string ExeName { get; set; } = string.Empty;
    public string ClassName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string MonitorDevice { get; set; } = string.Empty;
    public int MonitorIndex { get; set; }
    public double RelX { get; set; }
    public double RelY { get; set; }
    public double RelWidth { get; set; }
    public double RelHeight { get; set; }
    public WindowStateKind State { get; set; } = WindowStateKind.Normal;
    public int ZOrder { get; set; }
    public ContextKind Context { get; set; } = ContextKind.None;
    public string ContextValue { get; set; } = string.Empty;
    public List<string> TabTitles { get; set; } = new();
    public string VirtualDesktopId { get; set; } = string.Empty;
}

public sealed class SceneVersion
{
    public DateTimeOffset SavedAt { get; set; } = DateTimeOffset.Now;
    public List<WindowSnapshot> Windows { get; set; } = new();
}

public sealed class Scene
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset? LastUsedAt { get; set; }
    public bool IsAutoSnapshot { get; set; }
    public bool Pinned { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public List<WindowSnapshot> Windows { get; set; } = new();
    public List<SceneVersion> Versions { get; set; } = new();

    /// <summary>Share of windows that can be fully rebuilt (known exe or context).</summary>
    public int RestoreCompleteness => Windows.Count == 0
        ? 0
        : (int)Math.Round(100.0 * Windows.Count(w =>
            !string.IsNullOrEmpty(w.ExePath) || w.Context != ContextKind.None) / Windows.Count);

    /// <summary>Archives the current window list as a restorable version.</summary>
    public void RecordVersion(int keep = 10)
    {
        if (Windows.Count == 0) return;
        Versions.Insert(0, new SceneVersion
        {
            SavedAt = DateTimeOffset.Now,
            Windows = System.Text.Json.JsonSerializer.Deserialize<List<WindowSnapshot>>(
                System.Text.Json.JsonSerializer.Serialize(Windows)) ?? new(),
        });
        while (Versions.Count > keep)
            Versions.RemoveAt(Versions.Count - 1);
    }

    public int MonitorCount => Windows
        .Select(w => w.MonitorDevice)
        .Where(d => !string.IsNullOrEmpty(d))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Count();

    public string MetaText => $"{Windows.Count} 个窗口 · {Math.Max(1, MonitorCount)} 台显示器 · 还原 {RestoreCompleteness}%";
}
