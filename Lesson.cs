using System.Text.Json;
using System.Text.RegularExpressions;

namespace ShowMeHow;

/// <summary>
/// One lesson ("in Blender, help me make a pirate chest"): the goal, the planned steps, which are done,
/// which one the user is on, and the last thing shown. Saved after every change, so it survives restarts.
/// </summary>
public sealed class Lesson
{
    public string Goal { get; set; } = "";

    /// <summary>The app or game the lesson happens in, as Claude named it ("" until it can tell).</summary>
    public string App { get; set; } = "";

    public DateTime Created { get; set; } = DateTime.Now;
    public DateTime Updated { get; set; } = DateTime.Now;
    public List<LessonStep> Steps { get; set; } = [];
    public int Current { get; set; }
    public bool Complete { get; set; }

    /// <summary>The last instruction shown on screen, so the next turn knows what the user was asked to do.</summary>
    public LastCue? Cue { get; set; }

    /// <summary>What the user said and how the tutor answered, most recent last.</summary>
    public List<string> Conversation { get; set; } = [];

    public LessonStep? CurrentStep => Current >= 0 && Current < Steps.Count ? Steps[Current] : null;

    public string Summary =>
        Steps.Count == 0 ? Goal : $"{Goal} (step {Math.Min(Current + 1, Steps.Count)} of {Steps.Count})";
}

public sealed class LessonStep
{
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public bool Done { get; set; }
    public DateTime? DoneAt { get; set; }
}

public sealed class LastCue
{
    public string Say { get; set; } = "";
    public string Instruction { get; set; } = "";
    public string Kind { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
}

/// <summary>Lessons live in %APPDATA%\ShowMeHow\lessons: current.json, plus finished ones under archive\.</summary>
public static class LessonStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Dir => System.IO.Path.Combine(Settings.Dir, "lessons");
    private static string CurrentPath => System.IO.Path.Combine(Dir, "current.json");

    public static Lesson? LoadCurrent()
    {
        try
        {
            if (!File.Exists(CurrentPath)) return null;
            var l = JsonSerializer.Deserialize<Lesson>(File.ReadAllText(CurrentPath));
            return l is { Complete: false } ? l : null;
        }
        catch
        {
            return null;
        }
    }

    public static void Save(Lesson lesson)
    {
        lesson.Updated = DateTime.Now;
        Directory.CreateDirectory(Dir);
        var tmp = CurrentPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(lesson, Json));
        File.Move(tmp, CurrentPath, overwrite: true);
    }

    /// <summary>Moves the lesson out of the way (finished or abandoned), keeping it for reference.</summary>
    public static void Archive(Lesson lesson)
    {
        MemoryStore.RecordLesson(lesson);
        var archive = System.IO.Path.Combine(Dir, "archive");
        Directory.CreateDirectory(archive);
        var slug = Regex.Replace(lesson.Goal.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        if (slug.Length > 40) slug = slug[..40];
        var path = System.IO.Path.Combine(archive, $"{DateTime.Now:yyyyMMdd-HHmmss}-{slug}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(lesson, Json));
        if (File.Exists(CurrentPath)) File.Delete(CurrentPath);
    }
}
