using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ShowMeHow;

/// <summary>
/// Records a short, self-contained showcase for the README: a neutral stand-in app is drawn inside the overlay,
/// a scripted lesson plays over it, and the overlay renders its own frames to PNG files (nothing else on the
/// screen is captured). Run: ShowMeHow.exe showcase &lt;output folder&gt;
/// </summary>
public static class Showcase
{
    private static readonly Brush Bg = Hex("#1E1F22"), Bar = Hex("#2B2D31"), Panel = Hex("#26282C"),
        View = Hex("#2E3035"), Field = Hex("#1A1B1E"), Text = Hex("#C9CCD1"), Dim = Hex("#8A8F98"),
        Grid = Hex("#383A40"), Accent = Hex("#F0A030");

    public static async Task RunAsync(OverlayWindow ov, string outDir)
    {
        Directory.CreateDirectory(outDir);
        foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);

        double W = ov.ActualWidth, H = ov.ActualHeight, s = Math.Min(W / 1920, H / 1080);
        Point P(double x, double y) => new(x * s, y * s);

        var ui = BuildApp(ov.BackdropLayer, W, H, s);
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var ct = cts.Token;

        // ---- recording: the overlay renders itself at half size ~12 times a second ----
        var frames = new List<(string Path, long Ms)>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        int n = 0;
        int fw = (int)Math.Round(W * ov.Dpi.DpiScaleX / 2), fh = (int)Math.Round(H * ov.Dpi.DpiScaleY / 2);
        var saving = new List<Task>();
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(80) };
        timer.Tick += (_, _) =>
        {
            var bmp = new RenderTargetBitmap(fw, fh, 48 * ov.Dpi.DpiScaleX, 48 * ov.Dpi.DpiScaleY, PixelFormats.Pbgra32);
            bmp.Render(ov.Root);
            bmp.Freeze();
            var path = System.IO.Path.Combine(outDir, $"f{n++:0000}.png");
            frames.Add((path, clock.ElapsedMilliseconds));
            saving.Add(Task.Run(() => SavePng(bmp, path)));
        };

        void Still(string name)
        {
            var dpi = ov.Dpi;
            var bmp = new RenderTargetBitmap((int)Math.Round(W * dpi.DpiScaleX), (int)Math.Round(H * dpi.DpiScaleY), 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            bmp.Render(ov.Root);
            bmp.Freeze();
            saving.Add(Task.Run(() => SavePng(bmp, System.IO.Path.Combine(outDir, "still-" + name + ".png"))));
        }

        var lesson = new Lesson
        {
            Goal = "Make a pirate chest",
            Current = 0,
            Steps =
            [
                new() { Title = "Open the Add menu", Detail = "Click Add in the menu bar." },
                new() { Title = "Add a cube", Detail = "Choose Cube for the chest body." },
                new() { Title = "Shape the chest", Detail = "Set Scale X to 2 and Z to 1.2." },
                new() { Title = "Add the lid" },
                new() { Title = "Add metal bands" },
            ],
        };
        void Advance(string status)
        {
            lesson.Steps[lesson.Current].Done = true;
            lesson.Current++;
            ov.UpdateHud(lesson, status);
        }

        try
        {
            await Task.Delay(400, ct);
            timer.Start();
            ov.ShowCursor(P(1000, 760));
            ov.UpdateHud(lesson, "Checking your screen…");
            ov.ShowThinking(true, "Looking");
            await Task.Delay(1300, ct);
            ov.ShowThinking(false);
            ov.UpdateHud(lesson, "Click Add in the menu bar.");

            // 1. Click Add
            var blue = InkStyle.From("blue", "medium", -6);
            var near = await ov.DrawAnnotationAsync("circle", ui.AddMenu, ct, blue);
            await ov.WriteAsync("Click Add", near, ct, blue, P(250, 74));
            await ov.MoveCursorAsync(new Point(ui.AddMenu.X + ui.AddMenu.Width * 0.55, ui.AddMenu.Y + ui.AddMenu.Height * 0.6), ct);
            await Task.Delay(300, ct);
            Still("click-add");
            await ov.TapAsync(ct);
            ui.Dropdown.Visibility = Visibility.Visible;
            await ov.ClearInkAsync(ct);
            Advance("Now choose Cube.");

            // 2. Choose Cube
            var yellow = InkStyle.From("yellow", "medium", 0);
            await ov.DrawAnnotationAsync("highlight", ui.CubeItem, ct, yellow);
            await ov.WriteAsync("Then Cube", ui.CubeItem, ct, InkStyle.From("blue", "medium", -4), P(440, 86));
            await ov.MoveCursorAsync(new Point(ui.CubeItem.X + 50 * s, ui.CubeItem.Y + ui.CubeItem.Height * 0.55), ct);
            await ov.TapAsync(ct);
            ui.Dropdown.Visibility = Visibility.Collapsed;
            ui.Cube.Visibility = Visibility.Visible;
            await ov.ClearInkAsync(ct);
            Advance("Set Scale X to 2 and Z to 1.2.");
            await Task.Delay(500, ct);

            // 3. Shape it, in the properties panel
            var red = InkStyle.From("red", "large", 3);
            await ov.DrawAnnotationAsync("rectangle", ui.ScaleRows, ct, red);
            await ov.WriteAsync("Set the size here", ui.ScaleRows, ct, InkStyle.From("red", "medium", -8), P(1130, 300));
            await Task.Delay(300, ct);
            Still("set-size");
            await ov.MoveCursorAsync(new Point(ui.ScaleRows.X + ui.ScaleRows.Width * 0.7, ui.ScaleRows.Y + 18 * s), ct);
            await ov.TapAsync(ct);
            ui.SetScale("2.000", "1.000", "1.200");
            await Frames.Animate(0.6, t =>
            {
                double e = HumanMotion.MinJerk(t);
                ui.CubeScale.ScaleX = 1 + e;
                ui.CubeScale.ScaleY = 1 + 0.2 * e;
            }, ct);
            await ov.ClearInkAsync(ct);

            // 4. Point it out, at an angle
            var orange = InkStyle.From("orange", "medium", 30);
            var chest = ui.CubeBounds();
            await ov.DrawAnnotationAsync("arrow", chest, ct, orange);
            await ov.WriteAsync("Nice chest shape!", chest, ct, InkStyle.From("green", "medium", -10),
                new Point(chest.Left - 40 * s, chest.Bottom + 40 * s));
            await Task.Delay(500, ct);
            Still("annotate");
            Advance("Next: add the lid.");
            await Task.Delay(900, ct);
            await ov.ClearInkAsync(ct);

            await ov.CelebrateAsync("Step done!", ct);
            await Task.Delay(1800, ct);
            await ov.ClearInkAsync(ct);
            await Task.Delay(500, ct);
        }
        catch (OperationCanceledException) { }
        finally
        {
            timer.Stop();
            await Task.WhenAll(saving);
            File.WriteAllLines(System.IO.Path.Combine(outDir, "frames.txt"),
                frames.Select(f => $"{System.IO.Path.GetFileName(f.Path)} {f.Ms}"));
            ov.BackdropLayer.Children.Clear();
        }
    }

    private static void SavePng(BitmapSource bmp, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    // ===================== the stand-in app =====================

    private sealed class App
    {
        public Rect AddMenu, CubeItem, ScaleRows;
        public FrameworkElement Dropdown = null!, Cube = null!;
        public ScaleTransform CubeScale = null!;
        public TextBlock[] ScaleValues = null!;
        public Func<Rect> CubeBounds = null!;
        public void SetScale(params string[] v)
        {
            for (int i = 0; i < 3; i++) ScaleValues[i].Text = v[i];
        }
    }

    private static App BuildApp(Canvas c, double W, double H, double s)
    {
        var app = new App();
        c.Children.Clear();
        c.Width = W;
        c.Height = H;

        Box(c, 0, 0, W, H, Bg);
        // title bar and menu bar
        Box(c, 0, 0, W, 34 * s, Hex("#18191C"));
        Label(c, "Untitled  —  Modeler", 14 * s, 8 * s, 13 * s, Dim);
        Box(c, 0, 34 * s, W, 30 * s, Bar);
        string[] menu = ["File", "Edit", "View", "Add", "Object", "Help"];
        double x = 16 * s;
        foreach (var m in menu)
        {
            var t = Label(c, m, x, 40 * s, 14 * s, Text);
            t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (m == "Add") app.AddMenu = new Rect(x - 8 * s, 36 * s, t.DesiredSize.Width + 16 * s, 26 * s);
            x += t.DesiredSize.Width + 26 * s;
        }

        // left toolbar
        Box(c, 0, 64 * s, 54 * s, H - 64 * s, Panel);
        for (int i = 0; i < 7; i++)
            Box(c, 11 * s, (82 + i * 52) * s, 32 * s, 32 * s, i == 0 ? Hex("#3B5B8F") : Hex("#34363C"), 6 * s);

        // viewport with a floor grid
        double vx = 54 * s, vy = 64 * s, vw = 1440 * s, vh = H - 64 * s;
        Box(c, vx, vy, vw, vh, View);
        var vp = new Canvas { Width = vw, Height = vh, ClipToBounds = true };
        Canvas.SetLeft(vp, vx);
        Canvas.SetTop(vp, vy);
        c.Children.Add(vp);
        var horizon = new Point(vw * 0.48, vh * 0.30);
        for (int i = -24; i <= 24; i++)
            vp.Children.Add(new Line { X1 = horizon.X + i * 6 * s, Y1 = horizon.Y, X2 = horizon.X + i * 140 * s, Y2 = vh, Stroke = Grid, StrokeThickness = 1 });
        for (int j = 1; j < 16; j++)
        {
            double y = horizon.Y + Math.Pow(j / 15.0, 2.2) * (vh - horizon.Y);
            vp.Children.Add(new Line { X1 = 0, Y1 = y, X2 = vw, Y2 = y, Stroke = Grid, StrokeThickness = 1 });
        }
        vp.Children.Add(new Line { X1 = 0, Y1 = vh * 0.80, X2 = vw, Y2 = vh * 0.55, Stroke = Hex("#8C3B3B"), StrokeThickness = 1.4 });
        vp.Children.Add(new Line { X1 = vw * 0.30, Y1 = vh, X2 = vw * 0.62, Y2 = horizon.Y, Stroke = Hex("#5E7D3A"), StrokeThickness = 1.4 });

        // the cube (appears when added)
        var cubeCenter = new Point(vw * 0.47 + vx, vh * 0.62 + vy);
        double a = 95 * s;
        var cube = new Canvas { Width = 0, Height = 0, Visibility = Visibility.Collapsed };
        var top = Poly(new(0, -a * 0.55), new(a, -a * 0.05), new(0, a * 0.45), new(-a, -a * 0.05), Hex("#9DA1A8"));
        var left = Poly(new(-a, -a * 0.05), new(0, a * 0.45), new(0, a * 1.45), new(-a, a * 0.95), Hex("#7A7E86"));
        var right = Poly(new(a, -a * 0.05), new(0, a * 0.45), new(0, a * 1.45), new(a, a * 0.95), Hex("#5F636A"));
        foreach (var p in new[] { top, left, right })
        {
            p.Stroke = Accent;
            p.StrokeThickness = 1.6;
            p.StrokeLineJoin = PenLineJoin.Round;
            cube.Children.Add(p);
        }
        var scale = new ScaleTransform(1, 1, 0, a * 0.45);
        cube.RenderTransform = scale;
        Canvas.SetLeft(cube, cubeCenter.X);
        Canvas.SetTop(cube, cubeCenter.Y - a * 0.45);
        c.Children.Add(cube);
        app.Cube = cube;
        app.CubeScale = scale;
        app.CubeBounds = () =>
        {
            double hw = a * scale.ScaleX, cy = cubeCenter.Y - a * 0.45;
            return new Rect(cubeCenter.X - hw, cy + (-a * 0.55 - a * 0.45) * scale.ScaleY + a * 0.45, hw * 2, (a * 2) * scale.ScaleY);
        };

        // properties panel
        double px = 1494 * s, pw = W - px;
        Box(c, px, 64 * s, pw, H - 64 * s, Panel);
        Label(c, "Properties", px + 18 * s, 80 * s, 15 * s, Text, FontWeights.SemiBold);
        Label(c, "▾  Transform", px + 18 * s, 122 * s, 13 * s, Dim);
        string[] groups = ["Location", "Rotation", "Scale"];
        string[][] values = [["0 m", "0 m", "0 m"], ["0°", "0°", "0°"], ["1.000", "1.000", "1.000"]];
        var scaleValues = new TextBlock[3];
        double y0 = 156 * s;
        for (int g = 0; g < 3; g++)
        {
            for (int k = 0; k < 3; k++)
            {
                double ry = y0 + (g * 3 + k) * 32 * s + g * 14 * s;
                Label(c, (k == 0 ? groups[g] + "  " : "") + "XYZ"[k], px + 18 * s, ry + 5 * s, 13 * s, Dim)
                    .Width = 110 * s;
                Box(c, px + 150 * s, ry, 220 * s, 26 * s, Field, 4 * s);
                var v = Label(c, values[g][k], px + 162 * s, ry + 4 * s, 13 * s, Text);
                if (g == 2) scaleValues[k] = v;
            }
        }
        double sy = y0 + 6 * 32 * s + 2 * 14 * s;
        app.ScaleRows = new Rect(px + 10 * s, sy - 6 * s, 372 * s, 3 * 32 * s + 6 * s);
        app.ScaleValues = scaleValues;

        // the Add menu's dropdown (shown when Add is clicked)
        var dd = new Border
        {
            Background = Hex("#303237"),
            BorderBrush = Hex("#45484F"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6 * s),
            Padding = new Thickness(6 * s),
            Width = 210 * s,
            Visibility = Visibility.Collapsed,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = 0.5 },
        };
        var list = new StackPanel();
        foreach (var item in new[] { "Cube", "Sphere", "Cylinder", "Plane", "Light", "Camera" })
            list.Children.Add(new TextBlock
            {
                Text = item, Foreground = Text, FontSize = 14 * s, FontFamily = new FontFamily("Segoe UI"),
                Padding = new Thickness(10 * s, 6 * s, 10 * s, 6 * s),
            });
        dd.Child = list;
        double ddx = app.AddMenu.X, ddy = app.AddMenu.Bottom + 2 * s;
        Canvas.SetLeft(dd, ddx);
        Canvas.SetTop(dd, ddy);
        c.Children.Add(dd);
        app.Dropdown = dd;
        double rowH = (14 * s * 1.33) + 12 * s;
        app.CubeItem = new Rect(ddx + 8 * s, ddy + 7 * s, 194 * s, rowH);

        return app;
    }

    private static Rectangle Box(Canvas c, double x, double y, double w, double h, Brush fill, double radius = 0)
    {
        var r = new Rectangle { Width = w, Height = h, Fill = fill, RadiusX = radius, RadiusY = radius };
        Canvas.SetLeft(r, x);
        Canvas.SetTop(r, y);
        c.Children.Add(r);
        return r;
    }

    private static TextBlock Label(Canvas c, string text, double x, double y, double size, Brush fg, FontWeight? weight = null)
    {
        var t = new TextBlock
        {
            Text = text, Foreground = fg, FontSize = size, FontFamily = new FontFamily("Segoe UI"),
            FontWeight = weight ?? FontWeights.Normal,
        };
        Canvas.SetLeft(t, x);
        Canvas.SetTop(t, y);
        c.Children.Add(t);
        return t;
    }

    private static Polygon Poly(Point a, Point b, Point c, Point d, Brush fill) =>
        new() { Points = [a, b, c, d], Fill = fill };

    private static SolidColorBrush Hex(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}
