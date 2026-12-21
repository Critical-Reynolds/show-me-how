using SD = System.Drawing;
using SDD = System.Drawing.Drawing2D;
using WF = System.Windows.Forms;

namespace ShowMeHow;

/// <summary>
/// The notification-area icon: ask, resume or end a lesson, choose the model, toggle voice, the step panel and web
/// lookup, open the lesson memory folder, quit.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly WF.NotifyIcon _icon;
    private readonly Settings _settings;
    private readonly Func<bool> _hasLesson;

    public event Action? Ask;
    public event Action? Resume;
    public event Action? EndLesson;
    public event Action? Quit;
    public event Action<string>? ModelChosen;
    public event Action? SettingsChanged;

    public TrayIcon(Settings settings, Func<bool> hasLesson)
    {
        _settings = settings;
        _hasLesson = hasLesson;
        var menu = new WF.ContextMenuStrip();
        menu.Opening += (_, _) => Build(menu);
        Build(menu);

        _icon = new WF.NotifyIcon
        {
            Icon = MakeIcon(),
            Text = "Show Me How (double-tap Shift to ask)",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) => { if (e.Button == WF.MouseButtons.Left) Ask?.Invoke(); };
    }

    private void Build(WF.ContextMenuStrip menu)
    {
        menu.Items.Clear();
        menu.Items.Add("Ask…  (double-tap Shift)", null, (_, _) => Ask?.Invoke());

        var resume = new WF.ToolStripMenuItem("Resume lesson", null, (_, _) => Resume?.Invoke()) { Enabled = _hasLesson() };
        var end = new WF.ToolStripMenuItem("End lesson", null, (_, _) => EndLesson?.Invoke()) { Enabled = _hasLesson() };
        menu.Items.Add(resume);
        menu.Items.Add(end);
        menu.Items.Add(new WF.ToolStripSeparator());

        var models = new WF.ToolStripMenuItem("Claude model");
        foreach (var (alias, name) in Settings.Models)
        {
            var item = new WF.ToolStripMenuItem(name)
            {
                Checked = alias.Equals(_settings.Model, StringComparison.OrdinalIgnoreCase),
            };
            item.Click += (_, _) => ModelChosen?.Invoke(alias);
            models.DropDownItems.Add(item);
        }
        menu.Items.Add(models);

        var voice = new WF.ToolStripMenuItem("Listen when the box opens") { Checked = _settings.Voice };
        voice.Click += (_, _) => { _settings.Voice = !_settings.Voice; _settings.Save(); SettingsChanged?.Invoke(); };
        menu.Items.Add(voice);

        var steps = new WF.ToolStripMenuItem("Show the steps panel") { Checked = _settings.ShowSteps };
        steps.Click += (_, _) => { _settings.ShowSteps = !_settings.ShowSteps; _settings.Save(); SettingsChanged?.Invoke(); };
        menu.Items.Add(steps);

        var web = new WF.ToolStripMenuItem("Look things up on the web") { Checked = _settings.WebLookup };
        web.Click += (_, _) => { _settings.WebLookup = !_settings.WebLookup; _settings.Save(); SettingsChanged?.Invoke(); };
        menu.Items.Add(web);

        menu.Items.Add("Open what I've learned…", null, (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(MemoryStore.Dir);
                System.Diagnostics.Process.Start("explorer.exe", MemoryStore.Dir);
            }
            catch (Exception ex) { Tutor.Log("open memory: " + ex.Message); }
        });

        menu.Items.Add(new WF.ToolStripSeparator());
        menu.Items.Add("Quit Show Me How", null, (_, _) => Quit?.Invoke());
    }

    /// <summary>The same black-and-white arrow as the on-screen cursor.</summary>
    private static SD.Icon MakeIcon()
    {
        using var bmp = new SD.Bitmap(32, 32);
        using (var g = SD.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SDD.SmoothingMode.AntiAlias;
            g.Clear(SD.Color.Transparent);
            var pts = new[] { new SD.PointF(4, 3), new SD.PointF(29, 13), new SD.PointF(17.5f, 17.5f), new SD.PointF(13, 29) };
            using var fill = new SD.SolidBrush(SD.Color.FromArgb(18, 18, 20));
            using var pen = new SD.Pen(SD.Color.White, 2.4f) { LineJoin = SDD.LineJoin.Round };
            g.FillPolygon(fill, pts);
            g.DrawPolygon(pen, pts);
        }
        return SD.Icon.FromHandle(bmp.GetHicon());
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
