using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShowMeHow;

/// <summary>What Claude decides on one turn: progress through the plan, and the single next thing to show.</summary>
public sealed class TurnResult
{
    [JsonPropertyName("goal")] public string Goal { get; set; } = "";
    [JsonPropertyName("new_steps")] public List<StepDraft> NewSteps { get; set; } = [];
    [JsonPropertyName("current_step")] public int CurrentStep { get; set; }
    [JsonPropertyName("lesson_complete")] public bool LessonComplete { get; set; }
    [JsonPropertyName("reply")] public string Reply { get; set; } = "";
    [JsonPropertyName("say")] public string Say { get; set; } = "";
    [JsonPropertyName("instruction")] public string Instruction { get; set; } = "";
    [JsonPropertyName("action")] public CueAction Action { get; set; } = new();
    [JsonPropertyName("annotation")] public CueAnnotation Annotation { get; set; } = new();
    [JsonPropertyName("app_name")] public string AppName { get; set; } = "";
    [JsonPropertyName("front_is_app")] public bool FrontIsApp { get; set; }
    [JsonPropertyName("learned")] public List<string> Learned { get; set; } = [];
}

public sealed class StepDraft
{
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("detail")] public string Detail { get; set; } = "";
}

public sealed class CueAction
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "look";
    [JsonPropertyName("x")] public int X { get; set; }
    [JsonPropertyName("y")] public int Y { get; set; }
    [JsonPropertyName("x2")] public int X2 { get; set; }
    [JsonPropertyName("y2")] public int Y2 { get; set; }
    [JsonPropertyName("keys")] public string Keys { get; set; } = "";
}

public sealed class CueAnnotation
{
    [JsonPropertyName("shape")] public string Shape { get; set; } = "none";
    [JsonPropertyName("x")] public int X { get; set; }
    [JsonPropertyName("y")] public int Y { get; set; }
    [JsonPropertyName("w")] public int W { get; set; }
    [JsonPropertyName("h")] public int H { get; set; }
    [JsonPropertyName("color")] public string Color { get; set; } = "blue";
    [JsonPropertyName("size")] public string Size { get; set; } = "medium";
    [JsonPropertyName("angle")] public int Angle { get; set; }
    [JsonPropertyName("text_x")] public int TextX { get; set; }
    [JsonPropertyName("text_y")] public int TextY { get; set; }
}

/// <summary>Builds the tutor prompt and asks Claude (claude -p) for the next turn.</summary>
public static class TutorBrain
{
    private const string Schema = """
    {"type":"object","properties":{
      "goal":{"type":"string"},
      "new_steps":{"type":"array","items":{"type":"object","properties":{"title":{"type":"string"},"detail":{"type":"string"}},"required":["title","detail"]}},
      "current_step":{"type":"integer"},
      "lesson_complete":{"type":"boolean"},
      "reply":{"type":"string"},
      "say":{"type":"string"},
      "instruction":{"type":"string"},
      "action":{"type":"object","properties":{
        "kind":{"type":"string","enum":["click","double_click","right_click","drag","key","type","scroll","look"]},
        "x":{"type":"integer"},"y":{"type":"integer"},"x2":{"type":"integer"},"y2":{"type":"integer"},"keys":{"type":"string"}},
        "required":["kind","x","y","x2","y2","keys"]},
      "annotation":{"type":"object","properties":{
        "shape":{"type":"string","enum":["circle","rectangle","underline","highlight","arrow","none"]},
        "x":{"type":"integer"},"y":{"type":"integer"},"w":{"type":"integer"},"h":{"type":"integer"},
        "color":{"type":"string","enum":["blue","red","yellow","green","orange","purple","pink","white"]},
        "size":{"type":"string","enum":["small","medium","large"]},
        "angle":{"type":"integer"},
        "text_x":{"type":"integer"},"text_y":{"type":"integer"}},
        "required":["shape","x","y","w","h","color","size","angle","text_x","text_y"]},
      "app_name":{"type":"string"},
      "front_is_app":{"type":"boolean"},
      "learned":{"type":"array","items":{"type":"string"}}
    },
    "required":["goal","new_steps","current_step","lesson_complete","reply","say","instruction","action","annotation","app_name","front_is_app","learned"]}
    """;

    /// <param name="app">The window in front when the screenshot was taken (null: the desktop, taskbar or us).</param>
    /// <param name="memories">What was learned about this app in earlier lessons.</param>
    /// <param name="web">Whether Claude can search the web this turn.</param>
    public static string BuildPrompt(Lesson lesson, Screenshot shot, string whatHappened,
        AppInfo? app = null, IReadOnlyList<AppMemory>? memories = null, bool web = false)
    {
        var sb = new StringBuilder();
        sb.AppendLine("You are \"Show Me How\", a patient tutor that teaches someone to do things in desktop apps by pointing at their screen.");
        sb.AppendLine($"Read the image {System.IO.Path.GetFileName(shot.Path)} in the current directory: a {shot.ImageWidth}x{shot.ImageHeight} screenshot of the user's main monitor, taken just now.");
        sb.AppendLine($"All coordinates you return are pixels in that {shot.ImageWidth}x{shot.ImageHeight} image (origin top-left).");
        sb.AppendLine();
        sb.AppendLine($"LESSON GOAL: {lesson.Goal}");
        sb.AppendLine(lesson.App.Length > 0 ? $"LESSON APP: {lesson.App}" : "LESSON APP: not named yet");
        sb.AppendLine(app != null
            ? $"APP IN FRONT: {app.Describe()}"
            : "APP IN FRONT: none (the desktop, the taskbar or Show Me How itself has focus)");
        sb.AppendLine();

        foreach (var m in memories ?? [])
        {
            var text = MemoryStore.Describe(m);
            if (text.Length > 0) sb.AppendLine(text);
        }

        if (lesson.Steps.Count == 0)
        {
            sb.AppendLine("There is no plan yet. Write the plan in new_steps: 5 to 20 concrete, beginner-sized steps that reach the goal");
            sb.AppendLine("in the app shown (title: a few words; detail: one or two sentences). Set current_step to 0.");
        }
        else
        {
            sb.AppendLine("PLAN (index. [status] title: detail):");
            for (int i = 0; i < lesson.Steps.Count; i++)
            {
                var s = lesson.Steps[i];
                string status = s.Done ? "done" : i == lesson.Current ? "current" : "todo";
                sb.AppendLine($"{i}. [{status}] {s.Title}: {s.Detail}");
            }
        }
        sb.AppendLine();

        if (lesson.Cue != null)
            sb.AppendLine($"LAST INSTRUCTION SHOWN: \"{lesson.Cue.Instruction}\" ({lesson.Cue.Kind} at {lesson.Cue.X},{lesson.Cue.Y}).");

        var recent = lesson.Conversation.TakeLast(6).ToList();
        if (recent.Count > 0)
        {
            sb.AppendLine("RECENT CONVERSATION:");
            foreach (var line in recent) sb.AppendLine("  " + line);
        }
        sb.AppendLine($"WHAT JUST HAPPENED: {whatHappened}");
        sb.AppendLine();
        sb.AppendLine("""
        YOUR JOB THIS TURN
        1. Look at the screenshot and work out where the user really is. If the current step is visibly finished, move on:
           set current_step to the next unfinished step (steps before current_step count as done). If the user undid
           something, you may move current_step back.
        2. Give exactly ONE small next action for the current step, located on screen. Split multi-click steps into one
           action per turn (open the Add menu; next turn, choose Mesh; next turn, Cube).
           kind: click / double_click / right_click / drag (x,y to x2,y2) / key (keys like "Tab" or "Shift+A"; x,y = where
           the mouse should be, e.g. over the viewport) / type (keys = the text to type; x,y = the field) / scroll / look
           (just notice something; nothing to do).
        3. say: at most 6 words, handwritten next to the target ("Click Add", "Press Tab", "Drag to scale").
           instruction: one plain sentence with the detail.
        4. annotation marks the target: circle for small buttons or icons, rectangle for fields, panels or menu items,
           underline for a text label, highlight for a line of text or a menu entry, arrow to point at an area, none.
           x,y is the centre of the box and w,h its size, in image pixels. The action point should be inside it.
           Style it like a real teacher with a pen, and vary it from turn to turn:
           - color: one that stands out against what is behind it (blue is the default pen; red for warnings or
             "don't miss this"; yellow mostly for highlights; green for "well done"; white on very dark busy areas).
           - size: small for tight spots or small buttons, medium normally, large for emphasis or big areas.
           - angle: degrees clockwise, -180 to 180, for both the handwriting and the shape. Usually a slight natural
             tilt (-12 to 12), but turn it as far as needed to fit the space: along a diagonal, up a vertical edge
             (90 or -90), or so an arrow comes in from the clearest direction.
           - text_x, text_y: top-left of where to write the "say" text, in image pixels, in clear space near the target
             (never on top of it). Use 0,0 to let the app place it below the target.
        5. If the user said something, answer in reply (at most 2 short sentences, friendly); otherwise reply "".
           If they ask you to point something out or mark it ("draw a rectangle around the banker", "circle the
           bank booth", "where is the Add menu?"), do exactly that this turn: action kind = look at it, annotation =
           the shape and color they asked for (your choice if they didn't say) tightly around that thing, say = a
           short label ("Banker"). Don't move the lesson on for this turn.
           If they asked to change the plan, put replacements for the remaining steps in new_steps: they replace every
           step from current_step on, and current_step must then index into the new list. Otherwise new_steps = [].
        6. goal: repeat the goal, or a corrected version if the user changed it.
        7. When everything is finished, set lesson_complete = true (say something like "All done!").
        Keyboard shortcuts: when several keys make ONE operation (Blender's S, Z, 0.6, Enter to scale on Z; G, X, 2,
        Enter), give them together in one key action (keys: "S, Z, 0.6, Enter") with say like "S, Z, 0.6, Enter", not
        one key per turn. The app waits until the user stops typing before looking again.
        If the screenshot shows an operation still in progress (for example Blender's header showing a live scale or
        move value), the user is mid-way through your instruction: tell them only the remaining keys to finish it.
        Do not restart it, and only tell them to press Esc if something is actually wrong.
        Only point at things that are really on screen. If the needed app is not visible, the action is to open or focus it
        (e.g. its taskbar button). If a target is hidden, give the action that reveals it (open a menu, scroll, zoom).
        Unused numbers (x2, y2 for non-drags) are 0; unused keys is "".
        8. app_name: the proper name of the app or game this lesson happens in, as people call it ("Blender",
           "Old School RuneScape", "Microsoft Excel", "YouTube"), worked out from the goal, the APP IN FRONT window
           title and program, and the screenshot. If LESSON APP is already named, return exactly that name unless the
           user changed what they're learning. "" if you can't tell yet.
           front_is_app: true only if the APP IN FRONT window really is that app or game (not the desktop, a launcher,
           a browser showing something else, or another program).
        9. learned: 0 to 3 short facts about this app worth remembering for future lessons, each making sense on its
           own ("Export to FBX is under File > Export > FBX (.fbx)", "Ctrl+Shift+N makes a new layer", "The Varrock
           West bank is just south-west of the fountain"). Only things you confirmed on screen during this lesson or
           found by looking them up, not guesses, and nothing already in WHAT YOU LEARNED. Usually [].
        If WHAT YOU LEARNED or EARLIER LESSONS are given, use them: plan with what worked before, and build on lessons
        the user already finished rather than repeating them, unless they ask to.
        """);

        if (web)
            sb.AppendLine("""
            WEB LOOKUP: you can use WebSearch and WebFetch. Use them only when you are not sure how to do the next part
            in this app or game: an unfamiliar or niche program, a version whose menus have moved, a game quest or
            location, or when your last instruction didn't work and the user is stuck. When planning a lesson for an
            app or game you don't know well, look it up first. Don't look up things you already know or can see on
            screen. Each lookup makes the user wait, so do at most 2 per turn. Put what you found in learned.
            """);
        return sb.ToString();
    }

    public static async Task<(TurnResult Result, double Seconds)> AskAsync(string prompt, Screenshot shot, string? model,
        CancellationToken ct, bool web = false, Action<string, string>? onTool = null)
    {
        var (answer, secs) = await ClaudeRunner.RunAsync(
            prompt, Schema, model, System.IO.Path.GetDirectoryName(shot.Path)!,
            TimeSpan.FromMinutes(web ? 4 : 3), ct, web, onTool);
        var result = answer.Deserialize<TurnResult>() ?? throw new InvalidOperationException("Claude's answer was empty.");
        return (result, secs);
    }
}
