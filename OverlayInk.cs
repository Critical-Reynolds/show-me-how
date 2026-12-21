using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using static ShowMeHow.HumanMotion;

namespace ShowMeHow;

/// <summary>The virtual cursor and everything it draws: pen shapes, highlighter strokes and handwriting.</summary>
public partial class OverlayWindow
{
    // Thin, flowing, joined-up script, like the handwriting example the user gave. Colour, size and angle come from InkStyle.
    private static readonly FontFamily Handwriting = new("Segoe Script, Ink Free, Segoe Print");
    private static readonly Brush RippleInk = InkStyle.Default.Pen;

    private const double DrawSpeed = 640;   // DIPs per second while drawing a stroke

    // ===================== cursor =====================

    private System.Windows.Shapes.Path? _cursor;
    private readonly TranslateTransform _cursorPos = new();
    /// <summary>Scale of the 26-unit arrow: about 20 px tall, the size of the standard Windows pointer.</summary>
    private const double CursorSize = 0.75;
    private readonly ScaleTransform _cursorScale = new(CursorSize, CursorSize);

    /// <summary>Where the tip of the virtual cursor is, in DIPs.</summary>
    public Point CursorAt { get; private set; }

    public bool CursorVisible => _cursor is { Opacity: > 0.5 };

    private void EnsureCursor()
    {
        if (_cursor != null) return;
        // A flat navigation-style arrow, black with a white rim, pointing up-left with its tip at about (0,0).
        // Every corner (tip, both wings, the notch) is rounded with a small curve so it looks soft, not sharp.
        _cursor = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(
                "M1.2,2.97 Q0,0 2.97,1.2 L23.22,9.38 Q26,10.5 23.17,11.48 L16.39,13.84 Q14.5,14.5 13.84,16.39 " +
                "L11.48,23.17 Q10.5,26 9.38,23.22 Z"),
            Fill = new SolidColorBrush(Color.FromRgb(0x12, 0x12, 0x14)),
            Stroke = Brushes.White,
            StrokeThickness = 2.2,
            StrokeLineJoin = PenLineJoin.Round,
            Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 2, Opacity = 0.45 },
            Opacity = 0,
        };
        var tg = new TransformGroup();
        tg.Children.Add(_cursorScale);
        tg.Children.Add(_cursorPos);
        _cursor.RenderTransform = tg;
        CursorLayer.Children.Add(_cursor);
    }

    private void SetCursor(Point p)
    {
        _cursorPos.X = p.X;
        _cursorPos.Y = p.Y;
        CursorAt = p;
        if (_thinking != null) PlaceThinking();
    }

    /// <summary>Fades the cursor in. If it is hidden it appears at <paramref name="at"/> (default: the real mouse).</summary>
    public void ShowCursor(Point? at = null)
    {
        EnsureCursor();
        if (!CursorVisible) SetCursor(at ?? RealMouseDip());
        _cursor!.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));
    }

    public void HideCursor()
    {
        _cursor?.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(300)));
    }

    /// <summary>Glides the cursor to a point along a human-looking path, with a small overshoot on long moves.</summary>
    public async Task MoveCursorAsync(Point target, CancellationToken ct, bool overshoot = true)
    {
        EnsureCursor();
        var start = CursorAt;
        double d = (target - start).Length;
        if (d < 1.5) { SetCursor(target); return; }

        if (overshoot && d > 120)
        {
            var dir = (target - start) / d;
            var perp = new Vector(-dir.Y, dir.X);
            var over = target + dir * Math.Min(d * 0.04, 14) * Rand(0.6, 1.0) + perp * Rand(-3, 3);
            await SegmentAsync(start, over, Duration(d) * 0.9, ct);
            await SegmentAsync(over, target, Rand(0.12, 0.2), ct);
        }
        else
        {
            await SegmentAsync(start, target, Duration(d), ct);
        }
    }

    private Task SegmentAsync(Point a, Point b, double seconds, CancellationToken ct)
    {
        var (c1, c2) = Controls(a, b);
        return Frames.Animate(seconds, t => SetCursor(Bezier(a, c1, c2, b, MinJerk(t))), ct);
    }

    /// <summary>A click gesture: the cursor dips and a ripple spreads from its tip.</summary>
    public async Task TapAsync(CancellationToken ct, bool right = false)
    {
        EnsureCursor();
        var at = CursorAt;
        var ripple = new Ellipse
        {
            Stroke = right ? Brushes.Orange : RippleInk,
            StrokeThickness = 2.5,
            Width = 8, Height = 8,
            IsHitTestVisible = false,
        };
        Layer.Children.Add(ripple);

        var press = Frames.Animate(0.22, t =>
        {
            double s = CursorSize * (1 - 0.19 * Math.Sin(Math.PI * t));
            _cursorScale.ScaleX = s;
            _cursorScale.ScaleY = s;
        }, ct);
        var spread = Frames.Animate(0.5, t =>
        {
            double r = 4 + 20 * MinJerk(t);
            ripple.Width = ripple.Height = r * 2;
            Canvas.SetLeft(ripple, at.X - r);
            Canvas.SetTop(ripple, at.Y - r);
            ripple.Opacity = 1 - t;
        }, ct);
        try { await Task.WhenAll(press, spread); }
        finally
        {
            Layer.Children.Remove(ripple);
            _cursorScale.ScaleX = _cursorScale.ScaleY = CursorSize;
        }
    }

    // ===================== drawing =====================

    /// <summary>Draws one stroke with the cursor: it travels to the start, then the line appears behind its tip.</summary>
    public async Task DrawStrokeAsync(IReadOnlyList<Point> pts, Brush brush, double thickness, Canvas layer,
        CancellationToken ct, double speed = DrawSpeed)
    {
        if (pts.Count < 2) return;
        await MoveCursorAsync(pts[0], ct, overshoot: false);

        var line = new Polyline
        {
            Stroke = brush,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        };
        line.Points.Add(pts[0]);
        layer.Children.Add(line);

        var cum = new double[pts.Count];
        for (int i = 1; i < pts.Count; i++) cum[i] = cum[i - 1] + (pts[i] - pts[i - 1]).Length;
        double total = cum[^1];
        double secs = Math.Clamp(total / speed, 0.15, 2.4);

        int next = 1;
        bool hasTip = false;
        await Frames.Animate(secs, t =>
        {
            double e = 0.5 - 0.5 * Math.Cos(Math.PI * t); // pen speeds up then slows at the end
            double s = total * e;

            // The last point of the polyline is a moving "tip" that sits exactly under the cursor.
            if (hasTip) line.Points.RemoveAt(line.Points.Count - 1);
            while (next < pts.Count && cum[next] <= s) line.Points.Add(pts[next++]);

            Point tip = pts[^1];
            if (next < pts.Count)
            {
                double seg = cum[next] - cum[next - 1];
                double u = seg > 0 ? (s - cum[next - 1]) / seg : 0;
                tip = pts[next - 1] + (pts[next] - pts[next - 1]) * u;
            }
            line.Points.Add(tip);
            hasTip = true;
            SetCursor(tip);
        }, ct);

        // finish cleanly with the exact points
        line.Points = new PointCollection(pts);
    }

    public async Task DrawStrokesAsync(IEnumerable<List<Point>> strokes, CancellationToken ct, InkStyle? style = null)
    {
        style ??= InkStyle.Default;
        var pen = style.Pen;
        foreach (var s in strokes)
        {
            await DrawStrokeAsync(s, pen, style.PenWidth, Ink, ct);
            await Task.Delay((int)Rand(40, 110), ct); // pen lifts between strokes
        }
    }

    /// <summary>
    /// Marks a target the way a teacher would, in the given colour, size and angle (the shape is turned about the
    /// target's centre). Returns the area that the handwriting should sit next to.
    /// </summary>
    public async Task<Rect> DrawAnnotationAsync(string shape, Rect box, CancellationToken ct, InkStyle? style = null)
    {
        style ??= InkStyle.Default;
        var centre = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
        List<List<Point>> Turn(List<List<Point>> strokes) => strokes.Select(s => style.Rotate(s, centre)).ToList();

        switch (shape)
        {
            case "circle":
                await DrawStrokesAsync(Turn(Sketch.Ellipse(box)), ct, style);
                return Inflate(box, 10);
            case "rectangle":
                await DrawStrokesAsync(Turn(Sketch.Rectangle(box)), ct, style);
                return Inflate(box, 8);
            case "underline":
                await DrawStrokesAsync(Turn(Sketch.Underline(box)), ct, style);
                return Inflate(box, 8);
            case "highlight":
                double thick = Sketch.HighlightThickness(box) * (style.Size == "large" ? 1.3 : style.Size == "small" ? 0.75 : 1);
                await DrawStrokeAsync(style.Rotate(Sketch.Highlight(box), centre), style.Highlighter, thick, HighlightLayer, ct, 520);
                return Inflate(box, 6);
            case "arrow":
                // Arrows point at the target from any direction: the angle swings the tail round the target.
                var (strokes, tail) = Sketch.Arrow(box, ScreenDip);
                var turned = Turn(strokes);
                var tailTurned = style.Rotate([tail], centre)[0];
                await DrawStrokesAsync(turned, ct, style);
                return new Rect(tailTurned.X - 6, tailTurned.Y - 6, 12, 12);
            default:
                return Inflate(box, 6);
        }
    }

    private static Rect Inflate(Rect r, double by)
    {
        r.Inflate(by, by);
        return r;
    }

    /// <summary>
    /// Writes text by hand, with the cursor moving along as the letters appear. The text goes at
    /// <paramref name="at"/> if given (its top-left, in DIPs), otherwise next to <paramref name="near"/>,
    /// and is turned by the style's angle about its starting point.
    /// </summary>
    public async Task WriteAsync(string text, Rect near, CancellationToken ct, InkStyle? style = null, Point? at = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        style ??= InkStyle.Default;

        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(Handwriting, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            style.TextSize, Brushes.Black, Dpi.PixelsPerDip)
        {
            MaxTextWidth = style.Size == "large" ? 700 : 480,
        };
        var geo = ft.BuildGeometry(new Point(0, 0));
        var b = geo.Bounds;
        if (b.IsEmpty) return;

        // Keep the whole (turned) text on screen: work out how big it is once rotated.
        double rad = style.Angle * Math.PI / 180;
        double rw = Math.Abs(b.Width * Math.Cos(rad)) + Math.Abs(b.Height * Math.Sin(rad));
        double rh = Math.Abs(b.Width * Math.Sin(rad)) + Math.Abs(b.Height * Math.Cos(rad));
        var pos = at is { } p0 ? p0 : PlaceText(near, rw, rh);
        if (Math.Abs(style.Angle) < 45)
        {
            pos.X = Math.Clamp(pos.X, 12, Math.Max(12, ActualWidth - rw - 12));
            pos.Y = Math.Clamp(pos.Y, 12, Math.Max(12, ActualHeight - rh - 12));
            pos = AvoidHud(pos, rw, rh, near);
        }
        else
        {
            pos.X = Math.Clamp(pos.X, 12, ActualWidth - 12);
            pos.Y = Math.Clamp(pos.Y, 12, ActualHeight - 12);
        }
        var origin = new Point(pos.X - b.Left, pos.Y - b.Top);

        // One even colour, no outline; the ink layer's soft shadow keeps it readable on busy app backgrounds.
        var container = new Canvas { Width = b.Right + 6, Height = b.Bottom + 6 };
        container.Children.Add(new System.Windows.Shapes.Path { Data = geo, Fill = style.Pen });

        // Any direction: turn the writing about where it starts (left end, near the baseline).
        var pivotLocal = new Point(b.Left, b.Top + b.Height * 0.7);
        var pivot = new Point(origin.X + pivotLocal.X, origin.Y + pivotLocal.Y);
        container.RenderTransform = new RotateTransform(style.Angle, pivotLocal.X, pivotLocal.Y);
        Point Turn(Point p) => style.Rotate([p], pivot)[0];

        // Reveal left to right with a soft edge, like ink being laid down.
        var edge = new GradientStop(Colors.Black, 0);
        var clear = new GradientStop(Colors.Transparent, 0.02);
        container.OpacityMask = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0),
            GradientStops = { new GradientStop(Colors.Black, 0), edge, clear, new GradientStop(Colors.Transparent, 1) },
        };
        Canvas.SetLeft(container, origin.X);
        Canvas.SetTop(container, origin.Y);
        Ink.Children.Add(container);

        var startTip = Turn(new Point(origin.X + b.Left, origin.Y + b.Top + b.Height * 0.6));
        await MoveCursorAsync(startTip, ct);

        double secs = Math.Clamp(text.Length * 0.085, 0.7, 3.6);
        double wiggles = Math.Max(3, text.Length * 1.1);
        double left = b.Left / container.Width, right = b.Right / container.Width;
        await Frames.Animate(secs, t =>
        {
            double p = left + (right - left) * t;
            edge.Offset = p;
            clear.Offset = Math.Min(1, p + 0.02);
            double x = origin.X + b.Left + b.Width * t;
            double y = origin.Y + b.Top + b.Height * (0.62 + 0.22 * Math.Sin(t * wiggles * Math.PI));
            SetCursor(Turn(new Point(x, y)));
        }, ct);
        container.OpacityMask = null;
    }

    /// <summary>If the text would sit on the step panel, moves it above or below the target, or beside the panel.</summary>
    private Point AvoidHud(Point pos, double w, double h, Rect near)
    {
        var hud = HudRect;
        if (hud.IsEmpty) return pos;
        hud.Inflate(10, 10);
        bool Clear(Point p) => !hud.IntersectsWith(new Rect(p, new Size(w, h)))
                               && p.X >= 8 && p.Y >= 8 && p.X + w <= ActualWidth - 8 && p.Y + h <= ActualHeight - 8;
        if (Clear(pos)) return pos;

        double x = Math.Clamp(near.Left, 12, Math.Max(12, ActualWidth - w - 12));
        var options = new[]
        {
            new Point(x, near.Top - 12 - h),                 // above the target
            new Point(x, near.Bottom + 12),                  // below the target
            new Point(hud.Left - w - 12, pos.Y),             // left of the panel
            new Point(hud.Right + 12, pos.Y),                // right of the panel
            new Point(pos.X, hud.Top - h - 12),              // above the panel
        };
        foreach (var o in options)
            if (Clear(o)) return o;
        return pos;
    }

    /// <summary>Puts text below the area if there is room, else above; kept on screen.</summary>
    private Point PlaceText(Rect near, double w, double h)
    {
        double x = Math.Clamp(near.Left, 12, Math.Max(12, ActualWidth - w - 12));
        double y = near.Bottom + 12;
        if (y + h > ActualHeight - 60) y = near.Top - 12 - h;
        y = Math.Clamp(y, 12, Math.Max(12, ActualHeight - h - 12));
        return new Point(x, y);
    }

    /// <summary>Whether any drawing is on screen.</summary>
    public bool HasInk => Ink.Children.Count > 0 || HighlightLayer.Children.Count > 0;

    /// <summary>Fades out every drawing (the cursor stays).</summary>
    public async Task ClearInkAsync(CancellationToken ct = default)
    {
        if (Ink.Children.Count == 0 && HighlightLayer.Children.Count == 0) return;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
        Ink.BeginAnimation(OpacityProperty, fade);
        HighlightLayer.BeginAnimation(OpacityProperty, fade);
        try { await Task.Delay(240, ct); }
        finally
        {
            Ink.Children.Clear();
            HighlightLayer.Children.Clear();
            Ink.BeginAnimation(OpacityProperty, null);
            HighlightLayer.BeginAnimation(OpacityProperty, null);
            Ink.Opacity = HighlightLayer.Opacity = 1;
        }
    }

    // ===================== gestures =====================

    /// <summary>Shows a drag: press, travel to the end along a drawn arrow, release.</summary>
    public async Task DragDemoAsync(Point from, Point to, CancellationToken ct, InkStyle? style = null)
    {
        await MoveCursorAsync(from, ct);
        await DrawStrokesAsync(Sketch.ArrowStrokes(from, to), ct, style);
        for (int i = 0; i < 2; i++)
        {
            await MoveCursorAsync(from, ct, overshoot: false);
            await Frames.Animate(0.12, t => _cursorScale.ScaleX = _cursorScale.ScaleY = CursorSize * (1 - 0.13 * t), ct);
            await MoveCursorAsync(to, ct, overshoot: false);
            await Frames.Animate(0.12, t => _cursorScale.ScaleX = _cursorScale.ScaleY = CursorSize * (0.87 + 0.13 * t), ct);
            await Task.Delay(350, ct);
        }
    }

    /// <summary>A small up-and-down wiggle that suggests scrolling.</summary>
    public async Task ScrollDemoAsync(CancellationToken ct)
    {
        var at = CursorAt;
        await Frames.Animate(0.9, t => SetCursor(at + new Vector(0, Math.Sin(t * Math.PI * 4) * 6)), ct);
        SetCursor(at);
    }

    /// <summary>Draws a big tick and writes a message in the middle of the screen.</summary>
    public async Task CelebrateAsync(string message, CancellationToken ct)
    {
        ShowCursor();
        await ClearInkAsync(ct);
        var c = new Point(ActualWidth / 2, ActualHeight / 2 - 40);
        var style = InkStyle.From("green", "large", -6);
        await DrawStrokesAsync(Sketch.CheckMark(c, 90), ct, style);
        await WriteAsync(message, new Rect(c.X - 110, c.Y + 30, 220, 10), ct, style);
    }
}
