using System.Text.Json;

namespace ShowMeHow;

/// <summary>User preferences, kept in %APPDATA%\ShowMeHow\settings.json.</summary>
public sealed class Settings
{
    /// <summary>Claude model alias (haiku, sonnet, opus) or a full model ID.</summary>
    public string Model { get; set; } = "sonnet";

    /// <summary>Start listening as soon as the pill opens (once the Whisper model is downloaded).</summary>
    public bool Voice { get; set; } = true;

    /// <summary>Show the step checklist panel.</summary>
    public bool ShowSteps { get; set; } = true;

    /// <summary>Let Claude search the web when it isn't sure how to do something in an app or game.</summary>
    public bool WebLookup { get; set; } = true;

    public static string Dir =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ShowMeHow");

    private static string FilePath => System.IO.Path.Combine(Dir, "settings.json");

    public static readonly (string Alias, string Name)[] Models =
    [
        ("haiku", "Haiku"),
        ("sonnet", "Sonnet"),
        ("opus", "Opus"),
    ];

    public static string DisplayName(string model) =>
        Models.FirstOrDefault(m => m.Alias.Equals(model, StringComparison.OrdinalIgnoreCase)).Name ?? model;

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { /* a broken settings file falls back to defaults */ }
        return new Settings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
