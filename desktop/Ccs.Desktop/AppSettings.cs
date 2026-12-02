using System.IO;
using System.Text.Json;

namespace Ccs.Desktop;

/// <summary>Per-user settings in %APPDATA%\CCS\settings.json. CCS_ROOT overrides Root.</summary>
public sealed class AppSettings
{
    public string? Root { get; set; }
    public string? User { get; set; }
    public string? DefinitionsDir { get; set; }

    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CCS", "settings.json");

    public static AppSettings Load()
    {
        AppSettings s;
        try { s = File.Exists(FilePath) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new() : new(); }
        catch (Exception) { s = new(); } // unreadable settings: start fresh, the user picks the share again
        var env = Environment.GetEnvironmentVariable("CCS_ROOT");
        if (!string.IsNullOrWhiteSpace(env)) s.Root = env;
        s.User ??= Environment.UserName;
        return s;
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
