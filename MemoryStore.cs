using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ShowMeHow;

/// <summary>What Show Me How has learned about one app or game, kept across lessons.</summary>
public sealed class AppMemory
{
    /// <summary>The app's proper name, as Claude named it ("Blender", "Old School RuneScape").</summary>
    public string Name { get; set; } = "";

    /// <summary>How its window is recognised (AppInfo.Key): "exe:blender", "site:youtube".</summary>
    public List<string> Keys { get; set; } = [];

    /// <summary>Short facts found while teaching it: where things are, shortcuts that work.</summary>
    public List<MemoryNote> Notes { get; set; } = [];

    /// <summary>Earlier lessons in this app, most recent last.</summary>
    public List<PastLesson> Lessons { get; set; } = [];

    public DateTime Updated { get; set; } = DateTime.Now;
}

public sealed class MemoryNote
{
    public string Text { get; set; } = "";
    public DateTime Added { get; set; } = DateTime.Now;
}

public sealed class PastLesson
{
    public string Goal { get; set; } = "";
    public DateTime When { get; set; }
    public bool Finished { get; set; }
    public int StepsDone { get; set; }
    public List<string> Steps { get; set; } = [];
}

/// <summary>
/// Long-term memory, one file per app in %APPDATA%\ShowMeHow\memory. Each lesson adds the facts Claude learned
/// and a summary of the lesson; the next lesson in the same app starts with them in Claude's prompt.
/// </summary>
public static class MemoryStore
{
    public const int MaxNotes = 40;
    public const int MaxLessons = 10;

    // Relaxed escaping keeps the files readable for people who open them (' and > instead of \u0027 and \u003E).
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    private static Dictionary<string, AppMemory>? _cache;

    public static string Dir => System.IO.Path.Combine(Settings.Dir, "memory");

    public static string Slug(string s)
    {
        var x = Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        return x.Length > 50 ? x[..50].Trim('-') : x;
    }

    private static Dictionary<string, AppMemory> All()
    {
        if (_cache != null) return _cache;
        var all = new Dictionary<string, AppMemory>();
        try
        {
            if (Directory.Exists(Dir))
                foreach (var f in Directory.GetFiles(Dir, "*.json"))
                {
                    try
                    {
                        var m = JsonSerializer.Deserialize<AppMemory>(File.ReadAllText(f));
                        if (m is { Name.Length: > 0 }) all[System.IO.Path.GetFileNameWithoutExtension(f)] = m;
                    }
                    catch { /* skip a damaged file */ }
                }
        }
        catch { /* no memory yet */ }
        return _cache = all;
    }

    /// <summary>The memory for an app by name, if there is one.</summary>
    public static AppMemory? Get(string? name) =>
        name is { Length: > 0 } && All().TryGetValue(Slug(name), out var m) ? m : null;

    /// <summary>The app whose window looks like this one (same program, or same site in a browser).</summary>
    public static AppMemory? ForKey(string? key) =>
        key == null ? null : All().Values.FirstOrDefault(m => m.Keys.Contains(key));

    /// <summary>A known app named in some text ("teach me Blender"), longest name first.</summary>
    public static AppMemory? MentionedIn(string text) =>
        All().Values
            .Where(m => m.Name.Length >= 3 &&
                        Regex.IsMatch(text, @"(?<![\w])" + Regex.Escape(m.Name) + @"(?![\w])", RegexOptions.IgnoreCase))
            .OrderByDescending(m => m.Name.Length)
            .FirstOrDefault();

    /// <summary>The same name give or take a version number or extra words ("Blender" and "Blender 4.2").</summary>
    public static bool SameApp(string a, string b)
    {
        string na = Slug(a), nb = Slug(b);
        return na.Length > 0 && nb.Length > 0 && (na == nb || na.StartsWith(nb + "-") || nb.StartsWith(na + "-"));
    }

    /// <summary>Adds what was learned this turn: the app's window key (if the app was in front) and new facts.</summary>
    public static void Learn(string name, string? key, IEnumerable<string> notes)
    {
        name = name.Trim();
        var slug = Slug(name);
        if (slug.Length == 0) return;

        var all = All();
        bool changed = false;
        if (!all.TryGetValue(slug, out var m))
        {
            m = new AppMemory { Name = name };
            all[slug] = m;
            changed = true;
        }

        if (key != null && !m.Keys.Contains(key))
        {
            // A window key belongs to one app: take it away from any other.
            foreach (var (otherSlug, other) in all)
                if (other != m && other.Keys.Remove(key)) Save(otherSlug, other);
            m.Keys.Add(key);
            if (m.Keys.Count > 12) m.Keys.RemoveAt(0);
            changed = true;
        }

        foreach (var raw in notes)
        {
            var n = Regex.Replace(raw ?? "", @"\s+", " ").Trim();
            if (n.Length < 6 || n.Length > 300) continue;
            if (m.Notes.Any(x => SameNote(x.Text, n))) continue;
            m.Notes.Add(new MemoryNote { Text = n });
            changed = true;
        }
        if (m.Notes.Count > MaxNotes) m.Notes.RemoveRange(0, m.Notes.Count - MaxNotes);

        if (changed) Save(slug, m);
    }

    /// <summary>Keeps a summary of a finished or abandoned lesson, so later lessons know what was covered.</summary>
    public static void RecordLesson(Lesson lesson)
    {
        if (lesson.App.Length == 0 || lesson.Steps.Count == 0) return;
        var slug = Slug(lesson.App);
        if (slug.Length == 0) return;
        var all = All();
        if (!all.TryGetValue(slug, out var m))
        {
            m = new AppMemory { Name = lesson.App };
            all[slug] = m;
        }
        m.Lessons.RemoveAll(p => p.Goal == lesson.Goal && p.When == lesson.Created);
        m.Lessons.Add(new PastLesson
        {
            Goal = lesson.Goal,
            When = lesson.Created,
            Finished = lesson.Complete,
            StepsDone = lesson.Steps.Count(s => s.Done),
            Steps = lesson.Steps.Select(s => s.Title).ToList(),
        });
        if (m.Lessons.Count > MaxLessons) m.Lessons.RemoveRange(0, m.Lessons.Count - MaxLessons);
        Save(slug, m);
    }

    /// <summary>Deletes everything learned about one app.</summary>
    public static bool Forget(AppMemory m)
    {
        var all = All();
        var slug = all.FirstOrDefault(kv => kv.Value == m).Key;
        if (slug == null) return false;
        all.Remove(slug);
        try { File.Delete(PathFor(slug)); } catch (Exception ex) { Tutor.Log("forget: " + ex.Message); }
        return true;
    }

    /// <summary>The memory as it goes into Claude's prompt.</summary>
    public static string Describe(AppMemory m)
    {
        var sb = new StringBuilder();
        if (m.Notes.Count > 0)
        {
            sb.AppendLine($"WHAT YOU LEARNED ABOUT {m.Name} IN EARLIER LESSONS ON THIS PC (trust the screen if it disagrees; the app may have been updated):");
            foreach (var n in m.Notes) sb.AppendLine("- " + n.Text);
        }
        var recent = m.Lessons.TakeLast(5).ToList();
        if (recent.Count > 0)
        {
            sb.AppendLine($"EARLIER LESSONS IN {m.Name}:");
            foreach (var p in recent)
            {
                var state = p.Finished ? "finished" : $"stopped after {p.StepsDone} of {p.Steps.Count} steps";
                var steps = AppInfo.Trim(string.Join("; ", p.Steps), 300);
                sb.AppendLine($"- {p.When:yyyy-MM-dd} \"{p.Goal}\" ({state}): {steps}");
            }
        }
        return sb.ToString();
    }

    private static bool SameNote(string a, string b)
    {
        string na = Regex.Replace(a.ToLowerInvariant(), "[^a-z0-9]+", ""), nb = Regex.Replace(b.ToLowerInvariant(), "[^a-z0-9]+", "");
        return na == nb || (nb.Length > 12 && na.Contains(nb)) || (na.Length > 12 && nb.Contains(na));
    }

    private static string PathFor(string slug) => System.IO.Path.Combine(Dir, slug + ".json");

    private static void Save(string slug, AppMemory m)
    {
        try
        {
            m.Updated = DateTime.Now;
            Directory.CreateDirectory(Dir);
            var path = PathFor(slug);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(m, Json));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            Tutor.Log("memory save: " + ex.Message);
        }
    }
}
