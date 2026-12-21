using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Threading;

namespace ShowMeHow;

/// <summary>
/// Runs a lesson: asks Claude for the next action, shows it with the cursor and pen, then waits for the user to
/// do it (a click on the target, or a pause after other activity) before checking the screen again.
/// Everything about the lesson is saved after each turn, so it can be resumed later.
/// </summary>
public sealed class Tutor
{
    private readonly OverlayWindow _ov;
    private readonly Settings _settings;
    private readonly Func<bool> _isPillOpen;
    private readonly string _shotDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ShowMeHow");

    private Lesson? _lesson;
    private TurnResult? _lastTurn;
    private Screenshot? _lastShot;
    private string _lastReason = "";

    private bool _busy;
    private string? _queuedReason;
    private CancellationTokenSource? _cueCts;
    private CancellationTokenSource? _turnCts;

    // What the user is expected to do now (physical screen pixels).
    private bool _watching;
    private string _cueKind = "";
    private Rect _targetPhys;
    private Point _dragFromPhys;
    private bool _dragStartedNearTarget;

    private readonly DispatcherTimer _idle;
    private DateTime _lastAutoTurn = DateTime.MinValue;
    private const double MinSecondsBetweenAutoTurns = 4;

    // Watching the screen itself, so we can react the moment a window has finished changing.
    private readonly ScreenWatcher _watcher = new();
    private DateTime _lastInput = DateTime.MinValue;   // last real click/key/scroll by the user
    private DateTime _cueShownAt = DateTime.MaxValue;  // when the current instruction finished drawing
    private TaskCompletionSource? _settleWait;         // a click on the target waiting for the window to settle
    private int _staleRetries;

    // The app or game the user is working in (the last window in front that wasn't us or the Windows shell).
    private AppInfo? _app;

    public event Action? LessonChanged;

    public Tutor(OverlayWindow overlay, InputHooks hooks, Settings settings, Func<bool> isPillOpen)
    {
        _ov = overlay;
        _settings = settings;
        _isPillOpen = isPillOpen;
        _lesson = LessonStore.LoadCurrent();

        _idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _idle.Tick += (_, _) => OnIdle();

        hooks.MouseDown += (x, y, b) => { NoteInput(); OnMouseDown(x, y, b); };
        hooks.MouseUp += OnMouseUp;
        hooks.KeyActivity += () => { NoteInput(); OnKey(); };
        hooks.WheelActivity += () => { NoteInput(); OnActivity(); };

        _watcher.Settled += OnScreenSettled;
    }

    private void NoteInput()
    {
        if (!_isPillOpen()) _lastInput = DateTime.Now;
    }

    /// <summary>
    /// Notes which app or game is in front. Called when the box opens (before it takes focus) and before each look.
    /// </summary>
    public AppInfo? NoteForeground()
    {
        var a = AppDetector.Foreground();
        if (a != null && a != _app)
        {
            if (_app == null || a.Key != _app.Key) Log($"app in front: {a.Key} \"{AppInfo.Trim(a.Title, 80)}\"");
            _app = a;
        }
        return _app;
    }

    /// <summary>The name of the app in front, as learned before (or as Windows reports it).</summary>
    public string? AppLabel => _app == null ? null : MemoryStore.ForKey(_app.Key)?.Name ?? _app.ShortName;

    /// <summary>What was learned before about the lesson's app and the app in front (at most two apps).</summary>
    /// <summary>
    /// Developer test (ShowMeHow.exe turntest "goal"): plans a lesson for the window in front without drawing anything,
    /// and logs what Claude decided, looked up and learned. Learned facts are saved to memory as in a real lesson.
    /// </summary>
    internal static async Task TestTurnAsync(string goal, Settings settings)
    {
        var app = AppDetector.Foreground();
        var shot = ScreenCapture.CapturePrimary(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ShowMeHow"));
        var lesson = new Lesson { Goal = goal };
        var memories = MemoriesFor(lesson, app);
        Log($"turntest goal=\"{goal}\" app={app?.Key ?? "none"} memory=[{string.Join(", ", memories.Select(m => m.Name))}] web={settings.WebLookup}");
        var prompt = TutorBrain.BuildPrompt(lesson, shot, $"The user just asked: \"{goal}\". Plan the lesson and give the first action.",
            app, memories, settings.WebLookup);
        var (r, secs) = await TutorBrain.AskAsync(prompt, shot, settings.Model, CancellationToken.None, settings.WebLookup,
            (tool, detail) => Log($"turntest tool {tool}: {detail}"));
        Remember(lesson, r, app);
        Log($"turntest {secs:0.0}s app=\"{r.AppName}\" front_is_app={r.FrontIsApp} say=\"{r.Say}\" learned=[{string.Join(" | ", r.Learned)}]");
        foreach (var s in r.NewSteps) Log("turntest   step: " + s.Title);
    }

    private static List<AppMemory> MemoriesFor(Lesson lesson, AppInfo? app)
    {
        var list = new List<AppMemory>();
        void Add(AppMemory? m) { if (m != null && !list.Contains(m)) list.Add(m); }
        Add(MemoryStore.Get(lesson.App));
        if (app != null) Add(MemoryStore.ForKey(app.Key));
        if (list.Count == 0) Add(MemoryStore.MentionedIn(lesson.Goal));
        return list.Take(2).ToList();
    }

    public Lesson? Lesson => _lesson;
    public bool HasSavedLesson => _lesson is { Complete: false };
    public bool IsRunning => _busy || _watching;

    /// <summary>Shown on start-up when a lesson was left unfinished.</summary>
    public void ShowSavedLessonHint()
    {
        if (_lesson == null) return;
        _ov.UpdateHud(_lesson, "Paused. Double-tap Shift and say \"resume\" to carry on.");
    }

    // ===================== what the user says =====================

    private static readonly Regex Next = new(@"^(next|done|skip|i did it|did it|finished|ok next|okay next)$");
    private static readonly Regex Back = new(@"^(back|go back|previous|undo step)$");
    private static readonly Regex Repeat = new(@"^(repeat|again|show me again|show me|what was that)$");
    private static readonly Regex Pause = new(@"^(pause|stop|hold on|wait)$");
    private static readonly Regex End = new(
        @"^(end lesson|stop lesson|cancel lesson|quit lesson|end session|stop session|end the lesson|end the session|end|cancel|i'm done|im done)$");
    private static readonly Regex Resume = new(@"^(resume|continue|carry on|keep going|resume lesson)$");
    private static readonly Regex Retry = new(@"^(retry|try again)$");
    private static readonly Regex NewLesson = new(@"^(new lesson|start over)\b[:,]?\s*(.*)$");
    private static readonly Regex Forget = new(
        @"^(forget (this app|this game|this program|it|everything|what you learned|what you've learned|what you have learned)( about (this|it))?)$");

    public async Task HandleTextAsync(string raw)
    {
        var text = raw.Trim();
        if (text.Length == 0) return;
        var t = Regex.Replace(text.ToLowerInvariant(), @"[.!?,]+$", "").Trim();

        if (t is "hide steps" or "show steps")
        {
            _settings.ShowSteps = t == "show steps";
            _settings.Save();
            _ov.HudEnabled = _settings.ShowSteps;
            return;
        }

        if (Forget.IsMatch(t))
        {
            var m = MemoryStore.Get(_lesson?.App) ?? (_app != null ? MemoryStore.ForKey(_app.Key) : null);
            if (m != null && MemoryStore.Forget(m))
            {
                Log($"forgot {m.Name}");
                _ov.ShowToast($"Okay, I've forgotten what I learned about {m.Name}.");
            }
            else _ov.ShowToast("I haven't learned anything about this app yet.");
            return;
        }

        var nl = NewLesson.Match(t);
        if (nl.Success)
        {
            EndLesson(archive: true, quiet: true);
            var goal = text[^nl.Groups[2].Length..].Trim();
            if (goal.Length > 0) await StartLessonAsync(goal);
            else _ov.ShowToast("Okay. Double-tap Shift and tell me what you'd like to learn.");
            return;
        }

        if (_lesson == null || _lesson.Complete)
        {
            await StartLessonAsync(text);
            return;
        }

        if (Resume.IsMatch(t)) { await RunTurnAsync("The user is resuming this lesson after a break. Check the screen to see where they are."); return; }
        if (Pause.IsMatch(t)) { PauseLesson(); return; }
        if (End.IsMatch(t)) { EndLesson(archive: true); return; }
        if (Retry.IsMatch(t)) { await RunTurnAsync(_lastReason.Length > 0 ? _lastReason : "Check the screen and continue."); return; }

        if (Repeat.IsMatch(t))
        {
            if (_lastTurn != null && _lastShot != null) StartCue(_lastTurn, _lastShot);
            else await RunTurnAsync("The user asked to see the instruction again.");
            return;
        }

        if (Next.IsMatch(t))
        {
            var step = _lesson.CurrentStep;
            if (step != null) { step.Done = true; step.DoneAt = DateTime.Now; }
            _lesson.Current = Math.Min(_lesson.Current + 1, _lesson.Steps.Count);
            LessonStore.Save(_lesson);
            await RunTurnAsync($"The user says they finished step \"{step?.Title}\". Continue with the next step.");
            return;
        }

        if (Back.IsMatch(t))
        {
            _lesson.Current = Math.Max(0, _lesson.Current - 1);
            if (_lesson.CurrentStep is { } s) { s.Done = false; s.DoneAt = null; }
            LessonStore.Save(_lesson);
            await RunTurnAsync("The user wants to go back to the previous step.");
            return;
        }

        _lesson.Conversation.Add("User: " + text);
        await RunTurnAsync($"The user said: \"{text}\". Answer in reply; change the plan only if they asked.");
    }

    public async Task StartLessonAsync(string goal)
    {
        EndLesson(archive: true, quiet: true);
        _lesson = new Lesson { Goal = goal };
        _lesson.Conversation.Add("User: " + goal);
        LessonStore.Save(_lesson);
        LessonChanged?.Invoke();
        await RunTurnAsync($"The user just asked: \"{goal}\". Plan the lesson and give the first action.");
    }

    public Task ResumeAsync() =>
        _lesson == null ? Task.CompletedTask
            : RunTurnAsync("The user is resuming this lesson after a break. Check the screen to see where they are.");

    public void PauseLesson()
    {
        StopCue();
        _turnCts?.Cancel();
        _ = _ov.ClearInkAsync();
        _ov.HideCursor();
        _ov.ShowThinking(false);
        if (_lesson != null) _ov.UpdateHud(_lesson, "Paused. Double-tap Shift and say \"resume\" to carry on.");
    }

    public void EndLesson(bool archive, bool quiet = false)
    {
        StopCue();
        _turnCts?.Cancel();
        _ov.ShowThinking(false);
        if (_lesson != null && archive) LessonStore.Archive(_lesson);
        bool had = _lesson != null;
        _lesson = null;
        _lastTurn = null;
        if (quiet) return;
        _ = _ov.ClearInkAsync();
        _ov.HideCursor();
        _ov.UpdateHud(null, null);
        if (had) _ov.ShowToast("Lesson closed. It's saved in your lesson history.");
        LessonChanged?.Invoke();
    }

    // ===================== a turn =====================

    private async Task RunTurnAsync(string reason)
    {
        if (_lesson == null) return;
        if (_busy) { _queuedReason = reason; return; }

        _busy = true;
        _lastReason = reason;
        StopCue();
        var cts = _turnCts = new CancellationTokenSource();
        try
        {
            _ov.ShowCursor();
            _ov.ShowThinking(true, _lesson.Steps.Count == 0 ? "Planning your lesson" : "Looking");
            _ov.UpdateHud(_lesson, _lesson.Steps.Count == 0 ? "Planning the steps…" : "Checking your screen…");

            var app = NoteForeground();
            var shot = await _ov.CaptureAsync(_shotDir);
            var shotAt = DateTime.Now;
            // Keep an eye on the screen while Claude thinks: if the user carries on and the window changes,
            // this answer will be out of date by the time it arrives.
            _watcher.Arm();
            _watcher.IgnoreFor(TimeSpan.FromMilliseconds(250)); // the overlay re-appearing after the screenshot

            bool web = _settings.WebLookup;
            var memories = MemoriesFor(_lesson, app);
            var prompt = TutorBrain.BuildPrompt(_lesson, shot, reason, app, memories, web);
            var lesson = _lesson;
            var (r, secs) = await TutorBrain.AskAsync(prompt, shot, _settings.Model, cts.Token, web,
                (tool, detail) => _ov.Dispatcher.BeginInvoke(() => OnClaudeTool(tool, detail, lesson, cts.Token)));
            Log($"turn {secs:0.0}s model={_settings.Model} step={r.CurrentStep} kind={r.Action.Kind} say=\"{r.Say}\" " +
                $"app=\"{r.AppName}\"{(r.FrontIsApp ? " (in front)" : "")} memory={memories.Count} reason=\"{reason}\"");
            if (cts.IsCancellationRequested || _lesson == null) return;

            Apply(_lesson, r, shot);
            Remember(_lesson, r, app);
            LessonStore.Save(_lesson);
            LessonChanged?.Invoke();

            bool stale = _watcher.ChangedSinceArm && _lastInput > shotAt;
            if (stale && !r.LessonComplete && _staleRetries < 2)
            {
                // Don't draw an instruction for a screen that no longer exists: look again straight away.
                _staleRetries++;
                Log("screen changed while thinking; checking again");
                _queuedReason = "The user kept working while you were thinking and the screen has changed. Check where they are now.";
                return;
            }
            _staleRetries = 0;
            _ov.ShowThinking(false);

            if (_lesson.Complete)
            {
                _ov.UpdateHud(_lesson, string.IsNullOrWhiteSpace(r.Reply) ? "Lesson complete!" : r.Reply);
                var done = _lesson;
                await _ov.CelebrateAsync(string.IsNullOrWhiteSpace(r.Say) ? "All done!" : r.Say, cts.Token);
                LessonStore.Archive(done);
                _lesson = null;
                LessonChanged?.Invoke();
                await Task.Delay(4000, cts.Token);
                await _ov.ClearInkAsync();
                _ov.HideCursor();
                _ov.UpdateHud(null, null);
                return;
            }

            _ov.UpdateHud(_lesson, string.IsNullOrWhiteSpace(r.Reply) ? r.Instruction : r.Reply);
            // If Claude repeats the instruction already on screen (the user hasn't done it yet, or the screen
            // hadn't changed when we looked), keep the drawing instead of drawing it all again.
            bool same = IsSameCue(_lastTurn, _lastShot, r, shot) && _ov.HasInk;
            _lastTurn = r;
            _lastShot = shot;
            StartCue(r, shot, redraw: !same);
        }
        catch (OperationCanceledException) { /* paused, ended or replaced */ }
        catch (Exception ex)
        {
            Log("turn failed: " + ex);
            _ov.ShowThinking(false);
            _ov.UpdateHud(_lesson, "Couldn't reach Claude: " + Short(ex.Message) + " Double-tap Shift and say \"retry\".");
        }
        finally
        {
            _busy = false;
            if (!_watching) _watcher.Disarm();
            if (_queuedReason is { } q)
            {
                _queuedReason = null;
                _ = RunTurnAsync(q);
            }
        }
    }

    private static string Short(string s) => s.Length > 160 ? s[..160] + "…" : s;

    /// <summary>Claude is looking something up: say so, since it makes the turn take longer.</summary>
    private void OnClaudeTool(string tool, string detail, Lesson lesson, CancellationToken ct)
    {
        if (ct.IsCancellationRequested || _lesson != lesson) return;
        if (tool == "WebSearch")
        {
            Log("web search: " + detail);
            _ov.ShowThinking(true, "Searching the web");
            _ov.UpdateHud(lesson, detail.Length > 0 ? $"Looking up: {AppInfo.Trim(detail, 80)}" : "Looking it up online…");
        }
        else if (tool == "WebFetch")
        {
            Log("web fetch: " + detail);
            var site = Uri.TryCreate(detail, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : "a web page";
            _ov.ShowThinking(true, "Reading a web page");
            _ov.UpdateHud(lesson, $"Reading {site}…");
        }
    }

    /// <summary>Names the lesson's app, and saves what Claude learned this turn to long-term memory.</summary>
    private static void Remember(Lesson lesson, TurnResult r, AppInfo? app)
    {
        var name = r.AppName?.Trim() ?? "";
        if (name.Length == 0 || name.Length > 60) return;
        // Keep the first name chosen unless Claude means a different app ("Blender 4.2" is still "Blender").
        if (lesson.App.Length == 0 || !MemoryStore.SameApp(lesson.App, name)) lesson.App = name;

        var learned = r.Learned.Where(n => !string.IsNullOrWhiteSpace(n)).Take(3).ToList();
        MemoryStore.Learn(lesson.App, r.FrontIsApp ? app?.Key : null, learned);
        if (learned.Count > 0) Log($"learned about {lesson.App}: {string.Join(" | ", learned)}");
    }

    private static void Apply(Lesson lesson, TurnResult r, Screenshot shot)
    {
        if (!string.IsNullOrWhiteSpace(r.Goal)) lesson.Goal = r.Goal.Trim();

        if (r.NewSteps.Count > 0)
        {
            int from = Math.Clamp(lesson.Steps.Count == 0 ? 0 : lesson.Current, 0, lesson.Steps.Count);
            lesson.Steps.RemoveRange(from, lesson.Steps.Count - from);
            lesson.Steps.AddRange(r.NewSteps.Select(s => new LessonStep { Title = s.Title.Trim(), Detail = s.Detail.Trim() }));
        }

        if (lesson.Steps.Count > 0)
        {
            int cur = Math.Clamp(r.CurrentStep, 0, lesson.Steps.Count - 1);
            for (int i = 0; i < lesson.Steps.Count; i++)
            {
                var s = lesson.Steps[i];
                if (i < cur && !s.Done) { s.Done = true; s.DoneAt = DateTime.Now; }
                if (i >= cur && s.Done) { s.Done = false; s.DoneAt = null; } // the user went back or redid it
            }
            lesson.Current = cur;
        }

        if (r.LessonComplete)
        {
            foreach (var s in lesson.Steps.Where(s => !s.Done)) { s.Done = true; s.DoneAt = DateTime.Now; }
            lesson.Current = lesson.Steps.Count;
            lesson.Complete = true;
        }

        if (!string.IsNullOrWhiteSpace(r.Reply)) lesson.Conversation.Add("Tutor: " + r.Reply.Trim());
        if (lesson.Conversation.Count > 40) lesson.Conversation.RemoveRange(0, lesson.Conversation.Count - 40);

        lesson.Cue = new LastCue
        {
            Say = r.Say, Instruction = r.Instruction, Kind = r.Action.Kind, X = r.Action.X, Y = r.Action.Y,
        };
    }

    // ===================== showing the cue =====================

    private void StopCue()
    {
        _cueCts?.Cancel();
        _cueCts = null;
        _watching = false;
        _idle.Stop();
        _watcher.Disarm();
        _cueShownAt = DateTime.MaxValue;
    }

    /// <summary>The instruction is on screen: from now on, a settled screen change after user input means progress.</summary>
    private void ArmWatch()
    {
        _cueShownAt = DateTime.Now;
        _watcher.Arm();
    }

    /// <summary>A tap animation is about to play; don't mistake our own cursor for a change in the app.</summary>
    private Task TapQuietlyAsync(CancellationToken ct, bool right = false)
    {
        _watcher.IgnoreFor(TimeSpan.FromMilliseconds(900));
        return _ov.TapAsync(ct, right);
    }

    /// <summary>Same kind of action at (nearly) the same place on screen.</summary>
    private static bool IsSameCue(TurnResult? a, Screenshot? sa, TurnResult b, Screenshot sb)
    {
        if (a == null || sa == null) return false;
        if (a.Action.Kind != b.Action.Kind || a.Annotation.Shape != b.Annotation.Shape) return false;
        var pa = new Point(a.Action.X * sa.ScaleToScreen, a.Action.Y * sa.ScaleToScreen);
        var pb = new Point(b.Action.X * sb.ScaleToScreen, b.Action.Y * sb.ScaleToScreen);
        return (pa - pb).Length < 30;
    }

    private void StartCue(TurnResult r, Screenshot shot, bool redraw = true)
    {
        StopCue();
        var cts = _cueCts = new CancellationTokenSource();

        double k = shot.ScaleToScreen;
        var a = r.Action;
        var n = r.Annotation;
        var actPhys = new Point(a.X * k, a.Y * k);

        // The target box: the annotation's box if it has one, else a small square round the action point.
        Rect boxImg = n.W > 2 && n.H > 2
            ? new Rect(n.X - n.W / 2.0, n.Y - n.H / 2.0, n.W, n.H)
            : new Rect(a.X - 14, a.Y - 14, 28, 28);
        var boxPhys = new Rect(boxImg.X * k, boxImg.Y * k, boxImg.Width * k, boxImg.Height * k);
        if (!boxPhys.Contains(actPhys)) boxPhys.Union(new Rect(actPhys.X - 10, actPhys.Y - 10, 20, 20));

        _cueKind = a.Kind;
        _targetPhys = boxPhys;
        _targetPhys.Inflate(18, 18);
        _dragFromPhys = actPhys;
        _dragStartedNearTarget = false;
        _watching = true;

        _ = redraw ? PlayCueAsync(r, k, boxPhys, actPhys, cts.Token) : RemindAsync(r, cts.Token);
    }

    /// <summary>The instruction on screen still stands: no redraw, just a tap to show it's still waiting.</summary>
    private async Task RemindAsync(TurnResult r, CancellationToken ct)
    {
        try
        {
            _ov.ShowCursor();
            ArmWatch();
            bool clicky = r.Action.Kind is "click" or "double_click" or "right_click";
            if (clicky) await TapQuietlyAsync(ct, right: r.Action.Kind == "right_click");
            while (!ct.IsCancellationRequested && clicky)
            {
                await Task.Delay(TimeSpan.FromSeconds(7), ct);
                await TapQuietlyAsync(ct, right: r.Action.Kind == "right_click");
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task PlayCueAsync(TurnResult r, double k, Rect boxPhys, Point actPhys, CancellationToken ct)
    {
        try
        {
            var a = r.Action;
            var n = r.Annotation;
            var style = InkStyle.From(n.Color, n.Size, n.Angle);
            var box = _ov.ToDip(boxPhys);
            var act = _ov.ToDip(actPhys.X, actPhys.Y);
            Point? textAt = n.TextX > 0 || n.TextY > 0 ? _ov.ToDip(n.TextX * k, n.TextY * k) : null;

            // Move the step panel out of the way of the target, the handwriting and (for drags) the drop point.
            var workArea = box;
            workArea.Union(act);
            if (textAt is { } ta) workArea.Union(new Rect(ta, new Size(260, 60)));
            else workArea.Union(new Rect(box.Left, box.Bottom, 300, 70));
            if (a.Kind == "drag") workArea.Union(_ov.ToDip(a.X2 * k, a.Y2 * k));
            _ov.AvoidArea(workArea);

            _ov.ShowCursor();
            await _ov.ClearInkAsync(ct);
            var near = await _ov.DrawAnnotationAsync(n.Shape, box, ct, style);
            await _ov.WriteAsync(r.Say, near, ct, style, textAt);

            // Rest the cursor so its tip points into the target without covering its label.
            var rest = new Point(act.X + Math.Min(box.Width * 0.25, 10), act.Y + Math.Min(box.Height * 0.25, 8));

            switch (a.Kind)
            {
                case "click":
                    await _ov.MoveCursorAsync(rest, ct);
                    await _ov.TapAsync(ct);
                    break;
                case "double_click":
                    await _ov.MoveCursorAsync(rest, ct);
                    await _ov.TapAsync(ct);
                    await _ov.TapAsync(ct);
                    break;
                case "right_click":
                    await _ov.MoveCursorAsync(rest, ct);
                    await _ov.TapAsync(ct, right: true);
                    break;
                case "drag":
                    var to = _ov.ToDip(a.X2 * k, a.Y2 * k);
                    await _ov.DragDemoAsync(act, to, ct, style);
                    break;
                case "scroll":
                    await _ov.MoveCursorAsync(rest, ct);
                    await _ov.ScrollDemoAsync(ct);
                    break;
                default:
                    await _ov.MoveCursorAsync(rest, ct);
                    break;
            }

            // Drawing is finished: start watching the screen for the user's progress.
            ArmWatch();

            // Keep gently drawing attention to a click target until the user acts.
            while (!ct.IsCancellationRequested && a.Kind is "click" or "double_click" or "right_click")
            {
                await Task.Delay(TimeSpan.FromSeconds(7), ct);
                await TapQuietlyAsync(ct, right: a.Kind == "right_click");
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log("cue failed: " + ex); }
    }

    // ===================== noticing that the user did it =====================

    private bool Watching => _watching && !_busy && _lesson != null && !_isPillOpen();

    private void OnMouseDown(int x, int y, MouseBtn btn)
    {
        if (!Watching) return;
        bool onTarget = _targetPhys.Contains(x, y);

        if (_cueKind == "drag")
        {
            _dragStartedNearTarget = (new Point(x, y) - _dragFromPhys).Length < 60;
            OnActivity();
            return;
        }

        bool rightKind = _cueKind switch
        {
            "right_click" => btn == MouseBtn.Right,
            "click" or "double_click" => btn == MouseBtn.Left,
            _ => false,
        };

        if (onTarget && rightKind)
        {
            _ = LookWhenSettledAsync(_cueKind == "double_click" ? 1800 : 1500, "The user clicked the target you pointed at.");
            return;
        }
        OnActivity();
    }

    private void OnMouseUp(int x, int y, MouseBtn btn)
    {
        if (!Watching) return;
        if (_cueKind == "drag" && _dragStartedNearTarget)
            _ = LookWhenSettledAsync(1500, "The user did a drag starting where you pointed.");
    }

    /// <summary>
    /// The user did what was asked. Look as soon as the app has finished reacting (the screen changed and went
    /// still again), rather than after a fixed delay. If nothing visibly changes, look after 0.7 s anyway.
    /// </summary>
    private async Task LookWhenSettledAsync(int maxMs, string reason)
    {
        _watching = false;
        _idle.Stop();
        _cueCts?.Cancel(); // stop the attention taps; the drawing stays in case the instruction is repeated
        _ov.ShowThinking(true, "Looking");

        var settled = _settleWait = new TaskCompletionSource();
        _watcher.Arm();
        _watcher.IgnoreFor(TimeSpan.FromMilliseconds(150)); // the thinking bubble appearing
        var start = DateTime.Now;
        try
        {
            while (true)
            {
                await Task.WhenAny(settled.Task, Task.Delay(60));
                double ms = (DateTime.Now - start).TotalMilliseconds;
                if (settled.Task.IsCompleted && ms >= 120) break;
                if (ms >= 700 && !_watcher.ChangedSinceArm) break;
                if (ms >= maxMs) break;
            }
        }
        finally
        {
            _settleWait = null;
        }
        _lastAutoTurn = DateTime.Now;
        await RunTurnAsync(reason);
    }

    /// <summary>The screen changed and has gone still.</summary>
    private void OnScreenSettled()
    {
        if (_settleWait is { } wait) { wait.TrySetResult(); return; }
        if (!Watching || _cueShownAt == DateTime.MaxValue) return;
        if (_lastInput < _cueShownAt) return; // the app changed by itself (an animation, a video): not progress

        // Wait for a short pause in the user's input (longer while typing a shortcut), then look.
        double quiet = _cueKind is "key" or "type" ? 1.5 : 0.4;
        double since = (DateTime.Now - _lastInput).TotalSeconds;
        _idle.Stop();
        _idle.Interval = TimeSpan.FromSeconds(Math.Max(0.05, quiet - since));
        _idle.Start();
    }

    private void OnKey()
    {
        if (!Watching) return;
        // Typing or a shortcut: check once they have clearly stopped (multi-key operations like S, Z, 0.6, Enter
        // take a few seconds, and looking half-way through confuses the next instruction).
        _idle.Interval = TimeSpan.FromSeconds(_cueKind is "key" or "type" ? 3.0 : 2.5);
        _idle.Stop();
        _idle.Start();
    }

    private void OnActivity()
    {
        if (!Watching) return;
        _idle.Interval = TimeSpan.FromSeconds(2.5);
        _idle.Stop();
        _idle.Start();
    }

    private void OnIdle()
    {
        _idle.Stop();
        if (!Watching) return;
        double wait = MinSecondsBetweenAutoTurns - (DateTime.Now - _lastAutoTurn).TotalSeconds;
        if (wait > 0)
        {
            _idle.Interval = TimeSpan.FromSeconds(wait);
            _idle.Start();
            return;
        }
        _lastAutoTurn = DateTime.Now;
        _ = RunTurnAsync("The user has been working (clicking or typing) since your last instruction. Check their progress.");
    }

    internal static void Log(string line)
    {
        try
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ShowMeHow", "log.txt");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
        }
        catch { /* logging must never break the app */ }
    }
}
