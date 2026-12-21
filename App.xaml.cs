using System.Windows;
using System.Windows.Threading;

namespace ShowMeHow;

/// <summary>
/// Show Me How. With no arguments it runs in the background: double-tap Shift to ask how to do something.
///
/// Test modes:
///   ShowMeHow.exe dot 960 540              draws a dot at a physical screen point (no Claude needed)
///   ShowMeHow.exe locate "the Add menu"    screenshots the main monitor, asks Claude where it is, draws a dot there
///   ShowMeHow.exe demo                     shows the cursor, shapes, highlighter and handwriting (no Claude needed)
///   ShowMeHow.exe ask "make a pirate chest in Blender"   starts the tutor with that goal straight away
///   --model haiku|sonnet|opus|&lt;model id&gt;   picks the Claude model for this run (or set SHOWMEHOW_MODEL)
/// </summary>
public partial class App : Application
{
    private OverlayWindow? _overlay;
    private Settings _settings = new();
    private string? _modelOverride;

    private InputHooks? _hooks;
    private PillWindow? _pill;
    private Tutor? _tutor;
    private VoiceInput? _voice;
    private TrayIcon? _tray;
    private Mutex? _single;
    private bool _downloadOffered;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, ex) =>
        {
            Tutor.Log("unhandled: " + ex.Exception);
            ex.Handled = true;
        };

        var args = TakeModel(e.Args);
        _settings = Settings.Load();
        string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "";

        try
        {
            switch (mode)
            {
                case "dot" when args.Length >= 3:
                    StartOverlay();
                    _overlay!.ShowDot(double.Parse(args[1]), double.Parse(args[2]), $"({args[1]}, {args[2]})");
                    CloseAfter(TimeSpan.FromSeconds(10));
                    break;
                case "locate" when args.Length >= 2:
                    StartOverlay();
                    await Locate(string.Join(' ', args.Skip(1)));
                    break;
                case "demo":
                    StartOverlay();
                    await Demo.RunAsync(_overlay!);
                    Shutdown();
                    break;
                case "showcase":
                    // Records the README demo: ShowMeHow.exe showcase <output folder>
                    StartOverlay();
                    await Showcase.RunAsync(_overlay!, args.Length >= 2 ? args[1]
                        : System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ShowMeHow", "showcase"));
                    Shutdown();
                    break;
                case "watchtest":
                    // Logs when the screen changes and settles, for N seconds (default 10).
                    var w = new ScreenWatcher();
                    var t0 = DateTime.Now;
                    w.Changed += () => Tutor.Log($"watchtest changed at {(DateTime.Now - t0).TotalMilliseconds:0} ms");
                    w.Settled += () => Tutor.Log($"watchtest settled at {(DateTime.Now - t0).TotalMilliseconds:0} ms");
                    w.Arm();
                    await Task.Delay(TimeSpan.FromSeconds(args.Length >= 2 ? double.Parse(args[1]) : 10));
                    w.Dispose();
                    Shutdown();
                    break;
                case "turntest" when args.Length >= 2:
                    // Plans a lesson for the window in front without drawing: ShowMeHow.exe turntest "change the font"
                    if (_modelOverride != null) _settings.Model = _modelOverride;
                    await Tutor.TestTurnAsync(string.Join(' ', args.Skip(1)), _settings);
                    Shutdown();
                    break;
                case "whatapp":
                    // Logs the app in front once a second for N seconds (default 5): ShowMeHow.exe whatapp 10
                    for (int i = 0; i < (args.Length >= 2 ? int.Parse(args[1]) : 5); i++)
                    {
                        var a = AppDetector.Foreground();
                        Tutor.Log(a == null ? "whatapp: (none)"
                            : $"whatapp: key={a.Key} name=\"{a.ShortName}\" known=\"{MemoryStore.ForKey(a.Key)?.Name}\" {a.Describe()}");
                        await Task.Delay(1000);
                    }
                    Shutdown();
                    break;
                default:
                    StartTutor(mode == "ask" && args.Length >= 2 ? string.Join(' ', args.Skip(1)) : null);
                    break;
            }
        }
        catch (Exception ex)
        {
            Tutor.Log("startup: " + ex);
            _overlay?.ClearMarks();
            _overlay?.ShowStatus(ex.Message);
            CloseAfter(TimeSpan.FromSeconds(10));
        }
    }

    private void StartOverlay()
    {
        _overlay = new OverlayWindow();
        _overlay.Show();
    }

    private string Model => _modelOverride ?? _settings.Model;

    // ===================== tutor mode =====================

    private void StartTutor(string? goal)
    {
        _single = new Mutex(true, "ShowMeHow.SingleInstance", out bool first);
        if (!first)
        {
            Shutdown();
            return;
        }

        StartOverlay();
        _overlay!.HudEnabled = _settings.ShowSteps;

        _hooks = new InputHooks();
        _pill = new PillWindow();
        _voice = new VoiceInput();
        _tutor = new Tutor(_overlay, _hooks, _settings, () => _pill.IsOpen);
        if (_modelOverride != null) _settings.Model = _modelOverride;

        _hooks.DoubleShift += TogglePill;
        _pill.Submitted += text => _ = _tutor.HandleTextAsync(text);
        _pill.MicClicked += OnMic;
        _pill.Typing += () => _voice.Cancel();
        _pill.ModelChosen += SetModel;

        _tray = new TrayIcon(_settings, () => _tutor.HasSavedLesson);
        _tray.Ask += TogglePill;
        _tray.Resume += () => _ = _tutor.ResumeAsync();
        _tray.EndLesson += () => _tutor.EndLesson(archive: true);
        _tray.ModelChosen += SetModel;
        _tray.SettingsChanged += () => _overlay.HudEnabled = _settings.ShowSteps;
        _tray.Quit += Shutdown;

        if (goal != null)
        {
            _ = _tutor.StartLessonAsync(goal);
        }
        else if (_tutor.HasSavedLesson)
        {
            _tutor.ShowSavedLessonHint();
        }
        else
        {
            _ = Welcome();
        }
    }

    private async Task Welcome()
    {
        await Task.Delay(400);
        var ov = _overlay!;
        var spot = new Point(ov.ActualWidth / 2 - 150, ov.ActualHeight - 260);
        ov.ShowCursor(new Point(ov.ActualWidth / 2, ov.ActualHeight - 120));
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            await ov.WriteAsync("Double-tap Shift to ask me", new Rect(spot, new Size(300, 1)), cts.Token,
                InkStyle.From("blue", "medium", -4), spot);
            await Task.Delay(3500, cts.Token);
        }
        catch (OperationCanceledException) { }
        if (_tutor is { IsRunning: false })
        {
            await ov.ClearInkAsync();
            ov.HideCursor();
        }
    }

    private void SetModel(string alias)
    {
        _modelOverride = null;
        _settings.Model = alias;
        _settings.Save();
        _pill?.SetModel(alias);
        _overlay?.ShowToast($"Using Claude {Settings.DisplayName(alias)}", 2.5);
    }

    private void TogglePill()
    {
        if (_pill == null || _tutor == null || _voice == null) return;
        if (_pill.IsOpen)
        {
            _voice.Cancel();
            _pill.Dismiss();
            return;
        }

        // Note the app or game the user is in now, before the box takes the focus away from it.
        _tutor.NoteForeground();

        string? status = null;
        if (_tutor.Lesson is { } l)
            status = _tutor.IsRunning
                ? $"In a lesson: {l.Summary}. Say \"next\", \"back\", \"repeat\", \"pause\", \"end lesson\", or ask a question."
                : $"Saved lesson: {l.Summary}. Say or type \"resume\", or ask for something new.";
        else if (!_voice.ModelReady)
            status = "Type your question, or click the mic to set up voice.";
        else if (_tutor.AppLabel is { } app)
            status = $"Ready to help with {app}. What would you like to do?";

        _pill.Open(Model, status);
        if (_settings.Voice && _voice.ModelReady) _ = Listen();
    }

    private async void OnMic()
    {
        if (_pill == null || _voice == null) return;
        if (_voice.IsListening) { _voice.Cancel(); return; }

        if (!_voice.ModelReady)
        {
            if (!_downloadOffered)
            {
                _downloadOffered = true;
                _pill.SetStatus("Voice runs Whisper on this PC. It needs a one-time download of the speech model (about 60 MB). Click the mic again to download it.");
                return;
            }
            try
            {
                _pill.SetStatus("Downloading the voice model…");
                await _voice.DownloadModelAsync(s => Dispatcher.Invoke(() => _pill.SetStatus(s)), CancellationToken.None);
                _pill.SetStatus("Voice is ready.");
            }
            catch (Exception ex)
            {
                Tutor.Log("model download: " + ex);
                _pill.SetStatus("Couldn't download the voice model: " + ex.Message);
                return;
            }
        }
        await Listen();
    }

    private async Task Listen()
    {
        if (_pill == null || _voice == null) return;
        _pill.SetListening(true);
        try
        {
            var text = await _voice.ListenAndTranscribeAsync(s => Dispatcher.BeginInvoke(() => _pill.SetStatus(s)));
            if (!_pill.IsOpen) return;
            if (text.Length > 0)
            {
                _pill.SetText(text);
                _pill.SetStatus(null);
                await Task.Delay(350); // let the user see what was heard
                if (_pill.IsOpen) _pill.Submit();
            }
            else
            {
                _pill.SetStatus("Didn't catch that. Click the mic to try again, or type.");
            }
        }
        catch (Exception ex)
        {
            Tutor.Log("voice: " + ex);
            _pill.SetStatus("Voice input failed: " + ex.Message);
        }
        finally
        {
            _pill.SetListening(false);
        }
    }

    // ===================== locate test mode =====================

    private async Task Locate(string target)
    {
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ShowMeHow");
        var shot = ScreenCapture.CapturePrimary(dir);

        _overlay!.ShowStatus($"Looking for {target}…");
        CloseAfter(TimeSpan.FromMinutes(3));

        try
        {
            var r = await ClaudeLocator.LocateAsync(shot, target, Model);
            _overlay.ClearMarks();
            Tutor.Log($"model={Model} target=\"{target}\" found={r.Found} image=({r.X},{r.Y}) " +
                      $"screen=({r.X * shot.ScaleToScreen:0},{r.Y * shot.ScaleToScreen:0}) label=\"{r.Label}\" seconds={r.Seconds:0.0}");
            if (!r.Found) _overlay.ShowStatus($"Couldn't see {target} on the main screen.");
            else _overlay.ShowDot(r.X * shot.ScaleToScreen, r.Y * shot.ScaleToScreen, $"{r.Label}  ·  {r.Seconds:0.0}s");
        }
        catch (Exception ex)
        {
            _overlay.ClearMarks();
            _overlay.ShowStatus(ex.Message);
            Tutor.Log(ex.ToString());
        }
        CloseAfter(TimeSpan.FromSeconds(10));
    }

    // ===================== helpers =====================

    /// <summary>Pulls "--model X" out of the arguments; falls back to the SHOWMEHOW_MODEL environment variable.</summary>
    private string[] TakeModel(string[] args)
    {
        var rest = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--model" && i + 1 < args.Length) _modelOverride = args[++i];
            else rest.Add(args[i]);
        }
        if (string.IsNullOrWhiteSpace(_modelOverride))
            _modelOverride = Environment.GetEnvironmentVariable("SHOWMEHOW_MODEL");
        if (string.IsNullOrWhiteSpace(_modelOverride)) _modelOverride = null;
        return rest.ToArray();
    }

    private DispatcherTimer? _closeTimer;

    private void CloseAfter(TimeSpan delay)
    {
        _closeTimer?.Stop();
        _closeTimer = new DispatcherTimer { Interval = delay };
        _closeTimer.Tick += (_, _) => Shutdown();
        _closeTimer.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _hooks?.Dispose();
        _voice?.Dispose();
        _single?.Dispose();
        base.OnExit(e);
    }
}
