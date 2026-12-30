using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DeskFlow.Core;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using Rectangle = System.Windows.Shapes.Rectangle;
using Path = System.IO.Path;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace DeskFlow;

public partial class MainWindow : Window
{
    private const int HotkeyPanel = 1;
    private const int HotkeySceneBase = 10;

    private readonly SceneStore _store = new(SceneStore.DefaultPath);
    private readonly WindowService _windows = new();
    private readonly DispatcherTimer _autoSnapshotTimer = new() { Interval = TimeSpan.FromMinutes(30) };

    private List<Scene> _scenes = new();
    private List<Scene> _visibleScenes = new();
    private int _selectedIndex;
    private bool _dialogOpen;
    private bool _exiting;
    private bool _applying;
    private Forms.NotifyIcon? _trayIcon;
    private HwndSource? _hwndSource;

    public MainWindow()
    {
        InitializeComponent();
        _scenes = _store.Load();
        _autoSnapshotTimer.Tick += (_, _) => SaveAutoSnapshot();
        SetupTrayIcon();
        try
        {
            using var runKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run");
            AutoStartCheck.IsChecked = runKey?.GetValue("DeskFlow") is not null;
        }
        catch { /* registry unavailable */ }
        RefreshScenes();
        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) => SearchBox.Focus();
    }

    // ---------- Scene library ----------
    private IReadOnlyList<Scene> SortedScenes() => _scenes
        .Where(s => s.DeletedAt is null)
        .OrderByDescending(s => s.Pinned)
        .ThenByDescending(s => s.LastUsedAt ?? s.UpdatedAt)
        .ToList();

    private void RefreshScenes()
    {
        var keyword = SearchBox.Text.Trim();
        _visibleScenes = SortedScenes()
            .Where(scene => keyword.Length == 0
                || scene.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || scene.Windows.Any(w =>
                    w.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                    || w.ExeName.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                    || w.ContextValue.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                    || w.TabTitles.Any(t => t.Contains(keyword, StringComparison.OrdinalIgnoreCase))))
            .ToList();
        _selectedIndex = Math.Clamp(_selectedIndex, 0, Math.Max(0, _visibleScenes.Count - 1));
        RenderCards();
    }

    private void RenderCards()
    {
        SceneCards.Children.Clear();
        EmptyState.Visibility = _visibleScenes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        for (var i = 0; i < _visibleScenes.Count; i++)
        {
            var scene = _visibleScenes[i];
            var index = i;
            var selected = i == _selectedIndex;

            var card = new Border
            {
                Width = 232,
                Height = 204,
                Margin = new Thickness(0, 0, 16, 16),
                Padding = new Thickness(16),
                CornerRadius = new CornerRadius(16),
                Background = Brushes.White,
                BorderThickness = new Thickness(selected ? 2 : 1),
                BorderBrush = selected
                    ? (Brush)FindResource("AccentBrush")
                    : (Brush)FindResource("BorderBrush"),
                Cursor = Cursors.Hand,
                Focusable = false,
                FocusVisualStyle = null,
            };
            card.ContextMenu = BuildCardMenu(scene);
            card.MouseLeftButtonDown += (_, e) =>
            {
                _selectedIndex = index;
                RenderCards();
                if (e.ClickCount == 2) _ = ApplySceneAsync(scene);
            };

            var stack = new StackPanel();
            stack.Children.Add(BuildPreview(scene));
            stack.Children.Add(new TextBlock
            {
                Text = (scene.Pinned ? "📌 " : string.Empty) + scene.Name,
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 14, 0, 5),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            stack.Children.Add(new TextBlock
            {
                Text = scene.MetaText,
                FontSize = 14,
                Foreground = (Brush)FindResource("MutedBrush"),
                TextWrapping = TextWrapping.Wrap,
            });
            card.Child = stack;
            SceneCards.Children.Add(card);
        }
    }

    private static Border BuildPreview(Scene scene)
    {
        const double width = 196;
        const double height = 92;
        var canvas = new Canvas { Width = width, Height = height };

        var extentX = Math.Max(1.0, scene.Windows
            .Select(w => w.MonitorIndex + w.RelX + w.RelWidth).DefaultIfEmpty(1).Max());
        var fills = new[]
        {
            new SolidColorBrush(Color.FromRgb(0xB9, 0xB0, 0xF5)),
            new SolidColorBrush(Color.FromRgb(0xC9, 0xCC, 0xD1)),
            new SolidColorBrush(Color.FromRgb(0xA8, 0x9C, 0xF0)),
            new SolidColorBrush(Color.FromRgb(0xD8, 0xDA, 0xDE)),
        };

        var ordered = scene.Windows.OrderByDescending(w => w.ZOrder).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            var w = ordered[i];
            var rectWidth = Math.Clamp(w.RelWidth / extentX * width, 14, width);
            var rectHeight = Math.Clamp(w.RelHeight * height, 10, height);
            var rect = new Rectangle
            {
                Width = rectWidth,
                Height = rectHeight,
                RadiusX = 5,
                RadiusY = 5,
                Fill = fills[i % fills.Length],
                Opacity = 0.92,
            };
            Canvas.SetLeft(rect, Math.Clamp((w.MonitorIndex + w.RelX) / extentX * width, 0, width - rectWidth));
            Canvas.SetTop(rect, Math.Clamp(w.RelY * height, 0, height - rectHeight));
            canvas.Children.Add(rect);
        }

        return new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0xF1, 0xF2, 0xF5)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(6),
            Child = canvas,
        };
    }

    private void SaveScenes() => _store.Save(_scenes);

    private void SaveScene_Click(object sender, RoutedEventArgs e)
    {
        var suggested = SuggestName();
        var dialog = new NameDialog(suggested) { Owner = this };
        _dialogOpen = true;
        bool? accepted;
        try { accepted = dialog.ShowDialog(); }
        finally { _dialogOpen = false; }
        if (accepted != true) return;

        var captured = _windows.Capture(dialog.SceneName);
        if (captured.Windows.Count == 0)
        {
            SetStatus("没有检测到可保存的窗口");
            return;
        }

        var existing = _scenes.FirstOrDefault(s =>
            string.Equals(s.Name, dialog.SceneName, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            existing.RecordVersion();
            existing.Windows = captured.Windows;
            existing.UpdatedAt = DateTimeOffset.Now;
            existing.IsAutoSnapshot = false;
        }
        else
        {
            _scenes.Add(captured);
        }
        SaveScenes();
        _selectedIndex = 0;
        RefreshScenes();
        SetStatus($"已保存场景「{dialog.SceneName}」（{captured.Windows.Count} 个窗口）");
    }

    private string SuggestName()
    {
        var ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "explorer", "ApplicationFrameHost", "TextInputHost", "SearchHost" };
        var app = _windows.Enumerate()
            .Select(w => Path.GetFileNameWithoutExtension(w.ExePath))
            .Where(name => !string.IsNullOrEmpty(name) && !ignored.Contains(name))
            .GroupBy(name => name, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .FirstOrDefault();
        return app is null ? $"场景 {DateTime.Now:HH:mm}" : $"{app} 场景";
    }

    private void SaveAutoSnapshot()
    {
        var scene = _windows.Capture($"自动快照 {DateTime.Now:HH:mm}");
        scene.IsAutoSnapshot = true;
        if (scene.Windows.Count == 0) return;
        _scenes.Add(scene);
        var autos = _scenes.Where(s => s.IsAutoSnapshot)
            .OrderByDescending(s => s.CreatedAt).Skip(5).ToList();
        foreach (var old in autos) _scenes.Remove(old);
        SaveScenes();
        RefreshScenes();
    }

    private async Task ApplySceneAsync(Scene scene)
    {
        if (_applying) return;
        _applying = true;
        try
        {
            SetStatus($"正在恢复「{scene.Name}」…");
            Hide();
            var report = await _windows.RestoreAsync(scene);
            scene.LastUsedAt = DateTimeOffset.Now;
            SaveScenes();
            RefreshScenes();
            var message = $"已恢复 {report.Matched} 个窗口"
                      + (report.Launched > 0 ? $"，新启动 {report.Launched} 个应用" : string.Empty)
                      + (report.Skipped > 0
                          ? $"，{report.Skipped} 个未找到"
                            + (report.NotFoundTitles.Count > 0
                                ? $"（{string.Join("、", report.NotFoundTitles.Take(3))}）"
                                : string.Empty)
                          : string.Empty);
            SetStatus(message);
            _trayIcon?.ShowBalloonTip(3000, $"DeskFlow · {scene.Name}", message,
                Forms.ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            ShowPanel();
            SetStatus($"恢复失败：{ex.Message}");
        }
        finally
        {
            _applying = false;
        }
    }

    private ContextMenu BuildCardMenu(Scene scene)
    {
        var menu = new ContextMenu();
        var apply = new MenuItem { Header = "应用场景" };
        apply.Click += (_, _) => _ = ApplySceneAsync(scene);
        var update = new MenuItem { Header = "更新为当前桌面" };
        update.Click += (_, _) => UpdateScene(scene);
        var pin = new MenuItem { Header = scene.Pinned ? "取消置顶" : "置顶" };
        pin.Click += (_, _) =>
        {
            scene.Pinned = !scene.Pinned;
            SaveScenes();
            RefreshScenes();
        };
        var history = new MenuItem { Header = $"历史版本（{scene.Versions.Count}）" };
        history.Click += (_, _) => ShowHistory(scene);
        var rename = new MenuItem { Header = "重命名" };
        rename.Click += (_, _) => RenameScene(scene);
        var export = new MenuItem { Header = "导出" };
        export.Click += (_, _) =>
        {
            _selectedIndex = Math.Max(0, _visibleScenes.IndexOf(scene));
            Export_Click(this, new RoutedEventArgs());
        };
        var delete = new MenuItem { Header = "删除" };
        delete.Click += (_, _) =>
        {
            _selectedIndex = Math.Max(0, _visibleScenes.IndexOf(scene));
            DeleteSelected();
        };
        menu.Items.Add(apply);
        menu.Items.Add(update);
        menu.Items.Add(pin);
        menu.Items.Add(history);
        menu.Items.Add(rename);
        menu.Items.Add(export);
        menu.Items.Add(new Separator());
        menu.Items.Add(delete);
        return menu;
    }

    private void UpdateScene(Scene scene)
    {
        var captured = _windows.Capture(scene.Name);
        if (captured.Windows.Count == 0)
        {
            SetStatus("没有检测到可保存的窗口");
            return;
        }
        scene.RecordVersion();
        scene.Windows = captured.Windows;
        scene.UpdatedAt = DateTimeOffset.Now;
        scene.IsAutoSnapshot = false;
        SaveScenes();
        RefreshScenes();
        SetStatus($"已更新场景「{scene.Name}」（{captured.Windows.Count} 个窗口）");
    }

    private void RenameScene(Scene scene)
    {
        var dialog = new NameDialog(scene.Name) { Owner = this };
        _dialogOpen = true;
        bool? accepted;
        try { accepted = dialog.ShowDialog(); }
        finally { _dialogOpen = false; }
        if (accepted != true) return;
        scene.Name = dialog.SceneName;
        scene.UpdatedAt = DateTimeOffset.Now;
        SaveScenes();
        RefreshScenes();
        SetStatus($"已重命名为「{scene.Name}」");
    }

    // ---------- Integrated caption bar ----------
    private Rect? _restoreBounds;
    private bool _isMaximized;

    private void CaptionDrag_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        if (e.ButtonState == MouseButtonState.Pressed && !_isMaximized)
        {
            try { DragMove(); }
            catch (InvalidOperationException) { /* mouse already released */ }
        }
    }

    private void CaptionMinimize_Click(object sender, RoutedEventArgs e) => Hide();

    private void CaptionClose_Click(object sender, RoutedEventArgs e) => Close();

    private void CaptionMaximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize()
    {
        if (_isMaximized && _restoreBounds is { } bounds)
        {
            Left = bounds.Left;
            Top = bounds.Top;
            Width = bounds.Width;
            Height = bounds.Height;
            RootCard.Margin = new Thickness(14);
            RootCard.CornerRadius = new CornerRadius(24);
            CaptionMaximizeButton.Content = "\uE922";
            _isMaximized = false;
        }
        else
        {
            _restoreBounds = new Rect(Left, Top, Width, Height);
            var workArea = SystemParameters.WorkArea;
            Left = workArea.Left;
            Top = workArea.Top;
            Width = workArea.Width;
            Height = workArea.Height;
            RootCard.Margin = new Thickness(0);
            RootCard.CornerRadius = new CornerRadius(0);
            CaptionMaximizeButton.Content = "\uE923";
            _isMaximized = true;
        }
    }

    private void ShowHistory(Scene scene)
    {
        if (scene.Versions.Count == 0)
        {
            SetStatus("这个场景还没有历史版本，更新一次后会自动保留旧版");
            return;
        }
        var items = scene.Versions
            .Select(v => $"{v.SavedAt:MM-dd HH:mm} · {v.Windows.Count} 个窗口")
            .ToList();
        var dialog = new ListDialog($"「{scene.Name}」的历史版本",
            "选择一个版本恢复，当前版本也会先被保留。", items, "恢复此版本")
        { Owner = this };
        _dialogOpen = true;
        try
        {
            if (dialog.ShowDialog() != true || dialog.Action != 1) return;
            var version = scene.Versions[dialog.SelectedIndex];
            scene.RecordVersion();
            scene.Windows = version.Windows;
            scene.UpdatedAt = DateTimeOffset.Now;
            SaveScenes();
            RefreshScenes();
            SetStatus($"已恢复「{scene.Name}」到 {version.SavedAt:MM-dd HH:mm} 的版本");
        }
        finally { _dialogOpen = false; }
    }

    private void RecycleBin_Click(object sender, RoutedEventArgs e)
    {
        var deleted = _scenes.Where(s => s.DeletedAt is not null)
            .OrderByDescending(s => s.DeletedAt).ToList();
        if (deleted.Count == 0)
        {
            SetStatus("回收站是空的");
            return;
        }
        var items = deleted
            .Select(s => $"{s.Name} · {s.Windows.Count} 个窗口 · {s.DeletedAt:MM-dd HH:mm} 删除")
            .ToList();
        var dialog = new ListDialog("回收站", "恢复场景，或彻底删除它。",
            items, "恢复场景", "彻底删除") { Owner = this };
        _dialogOpen = true;
        try
        {
            if (dialog.ShowDialog() != true) return;
            var scene = deleted[dialog.SelectedIndex];
            if (dialog.Action == 1)
            {
                scene.DeletedAt = null;
                SetStatus($"已恢复场景「{scene.Name}」");
            }
            else if (dialog.Action == 2)
            {
                _scenes.Remove(scene);
                SetStatus($"已彻底删除「{scene.Name}」");
            }
            SaveScenes();
            RefreshScenes();
        }
        finally { _dialogOpen = false; }
    }

    private void AutoStart_Changed(object sender, RoutedEventArgs e)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            if (key is null) return;
            if (AutoStartCheck.IsChecked == true)
            {
                key.SetValue("DeskFlow", $"\"{Environment.ProcessPath}\"");
                SetStatus("已开启开机自启");
            }
            else
            {
                key.DeleteValue("DeskFlow", throwOnMissingValue: false);
                SetStatus("已关闭开机自启");
            }
        }
        catch (Exception ex)
        {
            SetStatus($"开机自启设置失败：{ex.Message}");
        }
    }

    private void DeleteSelected()
    {
        if (_visibleScenes.Count == 0) return;
        var scene = _visibleScenes[_selectedIndex];
        var confirm = System.Windows.MessageBox.Show(
            $"把场景「{scene.Name}」移入回收站吗？之后可以恢复。", "DeskFlow",
            MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.OK) return;
        scene.DeletedAt = DateTimeOffset.Now;
        SaveScenes();
        RefreshScenes();
        SetStatus($"已把「{scene.Name}」移入回收站");
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (_visibleScenes.Count == 0) { SetStatus("没有可导出的场景"); return; }
        var scene = _visibleScenes[_selectedIndex];
        var dialog = new SaveFileDialog
        {
            Title = "导出场景",
            FileName = $"{scene.Name}.deskflow.json",
            Filter = "DeskFlow 场景 (*.json)|*.json",
        };
        _dialogOpen = true;
        try
        {
            if (dialog.ShowDialog() == true)
            {
                File.WriteAllText(dialog.FileName, SceneStore.Export(scene));
                SetStatus($"已导出「{scene.Name}」");
            }
        }
        finally { _dialogOpen = false; }
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "导入场景",
            Filter = "DeskFlow 场景 (*.json)|*.json|所有文件 (*.*)|*.*",
        };
        _dialogOpen = true;
        try
        {
            if (dialog.ShowDialog() != true) return;
            var scene = SceneStore.Import(File.ReadAllText(dialog.FileName));
            if (scene is null) { SetStatus("导入失败：文件格式不正确"); return; }
            scene.Id = Guid.NewGuid();
            scene.UpdatedAt = DateTimeOffset.Now;
            _scenes.Add(scene);
            SaveScenes();
            RefreshScenes();
            SetStatus($"已导入「{scene.Name}」");
        }
        catch (Exception ex)
        {
            SetStatus($"导入失败：{ex.Message}");
        }
        finally { _dialogOpen = false; }
    }

    // ---------- Keyboard / panel behavior ----------
    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = SearchBox.Text.Length == 0
            ? Visibility.Visible : Visibility.Collapsed;
        _selectedIndex = 0;
        RefreshScenes();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Hide();
                e.Handled = true;
                break;
            case Key.Enter:
                if (_visibleScenes.Count > 0)
                    _ = ApplySceneAsync(_visibleScenes[_selectedIndex]);
                e.Handled = true;
                break;
            case Key.Tab:
            case Key.Down:
            case Key.Right:
                if (_visibleScenes.Count > 0)
                {
                    _selectedIndex = (_selectedIndex + 1) % _visibleScenes.Count;
                    RenderCards();
                }
                e.Handled = true;
                break;
            case Key.Up:
            case Key.Left:
                if (_visibleScenes.Count > 0)
                {
                    _selectedIndex = (_selectedIndex - 1 + _visibleScenes.Count) % _visibleScenes.Count;
                    RenderCards();
                }
                e.Handled = true;
                break;
            case Key.Delete:
                if (SearchBox.Text.Length == 0 || Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
                {
                    DeleteSelected();
                    e.Handled = true;
                }
                break;
            case Key.K when Keyboard.Modifiers.HasFlag(ModifierKeys.Control):
                SearchBox.Focus();
                SearchBox.SelectAll();
                e.Handled = true;
                break;
        }
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (!_dialogOpen && !_applying && IsVisible)
            Hide();
    }

    private void Window_Closing(object sender, CancelEventArgs e)
    {
        if (_exiting) return;
        e.Cancel = true;
        Hide();
        SetStatus("已最小化到托盘，Ctrl+Alt+Space 唤出");
    }

    private void ShowPanel()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void TogglePanel()
    {
        if (IsVisible && IsActive) Hide();
        else ShowPanel();
    }

    private void SetStatus(string message) => StatusText.Text = message;

    private void AutoSnapshot_Changed(object sender, RoutedEventArgs e)
    {
        if (AutoSnapshotCheck.IsChecked == true)
        {
            _autoSnapshotTimer.Start();
            SetStatus("自动快照已开启（每 30 分钟，保留最近 5 份）");
        }
        else
        {
            _autoSnapshotTimer.Stop();
            SetStatus("自动快照已关闭");
        }
    }

    // ---------- Tray + global hotkeys ----------
    private void SetupTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开面板 (Ctrl+Alt+Space)", null, (_, _) => ShowPanel());
        menu.Items.Add("保存当前场景", null, (_, _) =>
        {
            ShowPanel();
            SaveScene_Click(this, new RoutedEventArgs());
        });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出 DeskFlow", null, (_, _) => ExitApp());

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)
                ?? System.Drawing.SystemIcons.Application,
            Text = "DeskFlow — Ctrl+Alt+Space 唤出",
            Visible = true,
            ContextMenuStrip = menu,
        };
        _trayIcon.DoubleClick += (_, _) => TogglePanel();
    }

    private void ExitApp()
    {
        _exiting = true;
        _trayIcon?.Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(handle);
        _hwndSource?.AddHook(WndProc);

        var modifiers = Win32.ModControl | Win32.ModAlt | Win32.ModNoRepeat;
        if (!Win32.RegisterHotKey(handle, HotkeyPanel, modifiers, 0x20)) // Space
            SetStatus("Ctrl+Alt+Space 注册失败，可能已被其它程序占用");
        for (var i = 1; i <= 9; i++)
            Win32.RegisterHotKey(handle, HotkeySceneBase + i, modifiers, (uint)(0x30 + i));
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Borderless window: report resize borders so edges can be dragged.
        const int wmNcHitTest = 0x0084;
        if (msg == wmNcHitTest && !_isMaximized)
        {
            var x = unchecked((short)(lParam.ToInt64() & 0xFFFF));
            var y = unchecked((short)((lParam.ToInt64() >> 16) & 0xFFFF));
            var point = PointFromScreen(new System.Windows.Point(x, y));
            const double border = 12;
            var left = point.X <= border;
            var right = point.X >= ActualWidth - border;
            var top = point.Y <= border;
            var bottom = point.Y >= ActualHeight - border;
            var hit = (left, right, top, bottom) switch
            {
                (true, _, true, _) => 13,   // HTTOPLEFT
                (_, true, true, _) => 14,   // HTTOPRIGHT
                (true, _, _, true) => 16,   // HTBOTTOMLEFT
                (_, true, _, true) => 17,   // HTBOTTOMRIGHT
                (true, _, _, _) => 10,      // HTLEFT
                (_, true, _, _) => 11,      // HTRIGHT
                (_, _, true, _) => 12,      // HTTOP
                (_, _, _, true) => 15,      // HTBOTTOM
                _ => 0,
            };
            if (hit != 0)
            {
                handled = true;
                return new IntPtr(hit);
            }
            return IntPtr.Zero;
        }

        if (msg != Win32.WmHotkey) return IntPtr.Zero;
        var id = wParam.ToInt32();
        if (id == HotkeyPanel)
        {
            TogglePanel();
            handled = true;
        }
        else if (id > HotkeySceneBase && id <= HotkeySceneBase + 9)
        {
            var scenes = SortedScenes();
            var index = id - HotkeySceneBase - 1;
            if (index < scenes.Count)
                _ = ApplySceneAsync(scenes[index]);
            handled = true;
        }
        return IntPtr.Zero;
    }

    protected override void OnClosed(EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        Win32.UnregisterHotKey(handle, HotkeyPanel);
        for (var i = 1; i <= 9; i++)
            Win32.UnregisterHotKey(handle, HotkeySceneBase + i);
        _trayIcon?.Dispose();
        base.OnClosed(e);
    }
}
