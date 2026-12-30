using DeskFlow.Core;

// Zero-dependency smoke tests: `dotnet run --project tests/DeskFlow.Core.Tests`
var failures = 0;
void Check(string name, bool condition)
{
    Console.WriteLine($"{(condition ? "PASS" : "FAIL")}  {name}");
    if (!condition) failures++;
}

var snapshot = new WindowSnapshot
{
    ExePath = @"C:\Program Files\Microsoft Visual Studio\devenv.exe",
    ExeName = "devenv.exe",
    ClassName = "HwndWrapper[DefaultDomain;;abc]",
    Title = "Program.cs - MyApp - Microsoft Visual Studio",
};

Check("Exact window matches",
    WindowMatching.Score(snapshot, snapshot.ExePath, snapshot.ClassName, snapshot.Title)
        >= WindowMatching.MatchThreshold);
Check("Same app, different file still matches",
    WindowMatching.Score(snapshot, snapshot.ExePath, snapshot.ClassName,
        "MainWindow.xaml - MyApp - Microsoft Visual Studio")
        >= WindowMatching.MatchThreshold);
Check("Different app does not match",
    WindowMatching.Score(snapshot, @"C:\Windows\notepad.exe", "Notepad", "无标题 - 记事本")
        < WindowMatching.MatchThreshold);
Check("WPF class GUID suffix is normalized",
    WindowMatching.NormalizeClass("HwndWrapper[DefaultDomain;;11111111-2222-3333-4444-555555555555]")
        == WindowMatching.NormalizeClass("HwndWrapper[DefaultDomain;;aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee]"));

var explorer = new WindowSnapshot
{
    ExePath = @"C:\Windows\explorer.exe",
    ExeName = "explorer.exe",
    ClassName = "CabinetWClass",
    Title = "项目资料",
    Context = ContextKind.ExplorerFolder,
    ContextValue = @"D:\项目资料",
};
Check("Explorer window with a different folder does not match",
    WindowMatching.Score(explorer, explorer.ExePath, explorer.ClassName, "下载", @"C:\Users\me\Downloads")
        < WindowMatching.MatchThreshold);
Check("Explorer window with the same folder matches via context",
    WindowMatching.Score(explorer, explorer.ExePath, explorer.ClassName, "项目资料", @"D:\项目资料")
        >= WindowMatching.MatchThreshold);
var steam = new WindowSnapshot { ClassName = "SDL_app", Title = "Steam" };
Check("Old scene without exe path still identifies Steam by class + title",
    WindowMatching.ExactClassAndTitle(steam, "SDL_app", "Steam")
    && !WindowMatching.ExactClassAndTitle(steam, "SDL_app", "Some Game"));
Check("Volatile digits are normalized",
    WindowMatching.NormalizeTitle("内存 1234 MB") == "内存 # MB");

// Geometry: a window occupying the right half of a 1920x1080 work area
// should land on the right half of a 2560x1440 work area.
var work1080 = new RectD(0, 0, 1920, 1040);
var (relX, relY, relW, relH) = Geometry.ToRelative(new RectD(960, 0, 960, 1040), work1080);
var restored = Geometry.ToAbsolute(
    new WindowSnapshot { RelX = relX, RelY = relY, RelWidth = relW, RelHeight = relH },
    new RectD(0, 0, 2560, 1400));
Check("Relative geometry scales across resolutions",
    Math.Abs(restored.X - 1280) < 1 && Math.Abs(restored.Width - 1280) < 1
    && Math.Abs(restored.Height - 1400) < 1);

// Scene store round-trip.
var path = Path.Combine(Path.GetTempPath(), $"deskflow-test-{Guid.NewGuid():N}", "scenes.json");
try
{
    var store = new SceneStore(path);
    var scene = new Scene { Name = "编码模式", Windows = { snapshot } };
    store.Save(new[] { scene });
    var loaded = store.Load();
    Check("Scene store round-trip",
        loaded.Count == 1 && loaded[0].Name == "编码模式"
        && loaded[0].Windows[0].ExeName == "devenv.exe");
    Check("Export/import round-trip",
        SceneStore.Import(SceneStore.Export(scene))?.Name == "编码模式");
}
finally
{
    var dir = Path.GetDirectoryName(path);
    if (dir is not null && Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
}

var versioned = new Scene { Name = "测试", Windows = { snapshot } };
versioned.RecordVersion();
versioned.Windows = new List<WindowSnapshot>();
Check("Scene version is recorded and restorable",
    versioned.Versions.Count == 1 && versioned.Versions[0].Windows[0].ExeName == "devenv.exe");
Check("Restore completeness reflects known exe paths",
    new Scene { Windows = { snapshot, new WindowSnapshot() } }.RestoreCompleteness == 50);

Console.WriteLine(failures == 0 ? "\nAll tests passed." : $"\n{failures} test(s) failed.");
return failures == 0 ? 0 : 1;
