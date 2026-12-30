using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskFlow.Core;

/// <summary>JSON scene storage with atomic replace, so a crash mid-write
/// cannot corrupt the scene library.</summary>
public sealed class SceneStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;

    public SceneStore(string path) => _path = path;

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DeskFlow", "scenes.json");

    public List<Scene> Load()
    {
        try
        {
            if (!File.Exists(_path)) return new List<Scene>();
            var json = File.ReadAllText(_path);
            return JsonSerializer.Deserialize<List<Scene>>(json, JsonOptions) ?? new List<Scene>();
        }
        catch
        {
            // A corrupt file should not stop the app from starting.
            return new List<Scene>();
        }
    }

    public void Save(IReadOnlyList<Scene> scenes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(scenes, JsonOptions));
        File.Move(temp, _path, overwrite: true);
    }

    public static string Export(Scene scene) =>
        JsonSerializer.Serialize(scene, JsonOptions);

    public static Scene? Import(string json) =>
        JsonSerializer.Deserialize<Scene>(json, JsonOptions);
}
