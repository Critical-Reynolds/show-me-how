using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace ShowMeHow;

/// <summary>The step checklist panel and the "thinking" bubble next to the cursor.</summary>
public partial class OverlayWindow
{
    private Border? _hud;
    private bool _hudEnabled = true;

    public bool HudEnabled
    {
        get => _hudEnabled;
        set { _hudEnabled = value; if (_hud != null) _hud.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }
    }

    private static SolidColorBrush B(byte a, byte r, byte g, byte b) => new(Color.FromArgb(a, r, g, b));

    /// <summary>Redraws the step panel: the goal, progress, a window of steps around the current one, and a status line.</summary>
    public void UpdateHud(Lesson? lesson, string? status)
    {
        if (_hud != null) HudLayer.Children.Remove(_hud);
        _hud = null;
        if (lesson == null && string.IsNullOrWhiteSpace(status)) return;

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = "SHOW ME HOW", FontSize = 10.5, FontWeight = FontWeights.Bold,
            Foreground = B(0x90, 0xFF, 0xFF, 0xFF), Margin = new Thickness(0, 0, 0, 4),
        });

        if (lesson != null)
        {
            stack.Children.Add(new TextBlock
            {
                Text = lesson.Goal, FontSize = 15.5, FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
            });

            int n = lesson.Steps.Count, done = lesson.Steps.Count(s => s.Done);
            if (n > 0)
            {
                var bar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var track = new Grid { Height = 5, VerticalAlignment = VerticalAlignment.Center };
                track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = B(0x2A, 0xFF, 0xFF, 0xFF) });
                track.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(3), Background = B(0xFF, 0xFF, 0x45, 0x3A),
                    HorizontalAlignment = HorizontalAlignment.Left, Width = 230.0 * done / n,
                });
                bar.Children.Add(track);
                var count = new TextBlock
                {
                    Text = $"  {Math.Min(lesson.Current + 1, n)} / {n}", FontSize = 12, FontWeight = FontWeights.SemiBold,
                    Foreground = B(0xC0, 0xFF, 0xFF, 0xFF),
                };
                Grid.SetColumn(count, 1);
                bar.Children.Add(count);
                stack.Children.Add(bar);

                int from = Math.Max(0, lesson.Current - 2), to = Math.Min(n - 1, lesson.Current + 4);
                if (from > 0) stack.Children.Add(Muted($"✓  {from} earlier step{(from == 1 ? "" : "s")} done"));
                for (int i = from; i <= to; i++) stack.Children.Add(StepRow(lesson, i));
                if (to < n - 1) stack.Children.Add(Muted($"…  {n - 1 - to} more"));
            }
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            stack.Children.Add(new TextBlock
            {
                Text = status, FontSize = 12.5, FontStyle = FontStyles.Italic, TextWrapping = TextWrapping.Wrap,
                Foreground = B(0xD0, 0xFF, 0xD8, 0x6B), Margin = new Thickness(0, 8, 0, 0),
            });
        }

        _hud = new Border
        {
            Width = 300,
            CornerRadius = new CornerRadius(18),
            Background = B(0xE6, 0x17, 0x17, 0x1C),
            BorderBrush = B(0x38, 0xFF, 0xFF, 0xFF),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 12, 16, 14),
            Child = stack,
            Visibility = _hudEnabled ? Visibility.Visible : Visibility.Collapsed,
        };
        TextElement(_hud);
        _hud.Measure(new Size(300, double.PositiveInfinity));
        HudLayer.Children.Add(_hud);
        PositionHud();
    }

    // ===================== keeping the panel out of the way =====================

    private Rect _avoid = Rect.Empty;

    /// <summary>Where the step panel is now (empty if hidden), in DIPs.</summary>
    public Rect HudRect =>
        _hud is { Visibility: Visibility.Visible }
            ? new Rect(Canvas.GetLeft(_hud), Canvas.GetTop(_hud), _hud.DesiredSize.Width, _hud.DesiredSize.Height)
            : Rect.Empty;

    /// <summary>
    /// Tells the panel where the cursor is about to work, so it can move to a corner that doesn't cover it.
    /// </summary>
    public void AvoidArea(Rect area)
    {
        _avoid = area;
        PositionHud();
    }

    /// <summary>Bottom-right by default; otherwise the first corner that stays clear of the area being worked on.</summary>
    private void PositionHud()
    {
        if (_hud == null) return;
        double w = _hud.DesiredSize.Width, h = _hud.DesiredSize.Height;
        const double m = 20;
        double bottom = Math.Max(m, ActualHeight - h - 70); // above the taskbar
        var corners = new[]
        {
            new Point(ActualWidth - w - m, bottom),   // bottom-right
            new Point(m, bottom),                     // bottom-left
            new Point(ActualWidth - w - m, 90),       // top-right (below app title and menu bars)
            new Point(m, 90),                         // top-left
        };

        var keepClear = _avoid;
        if (!keepClear.IsEmpty) keepClear.Inflate(60, 60);
        var pick = corners.FirstOrDefault(c => keepClear.IsEmpty || !keepClear.IntersectsWith(new Rect(c, new Size(w, h))));
        if (pick == default) pick = corners[0];
        Canvas.SetLeft(_hud, pick.X);
        Canvas.SetTop(_hud, pick.Y);
    }

    private static void TextElement(Border b) => TextBlock.SetFontFamily(b, new FontFamily("Segoe UI"));

    private static TextBlock Muted(string text) => new()
    {
        Text = text, FontSize = 12, Foreground = B(0x80, 0xFF, 0xFF, 0xFF), Margin = new Thickness(0, 2, 0, 2),
    };

    private static FrameworkElement StepRow(Lesson lesson, int i)
    {
        var s = lesson.Steps[i];
        bool current = i == lesson.Current && !s.Done;
        string glyph = s.Done ? "✓" : current ? "▶" : "○";
        var glyphBrush = s.Done ? B(0xFF, 0x34, 0xC7, 0x59) : current ? B(0xFF, 0xFF, 0x45, 0x3A) : B(0x70, 0xFF, 0xFF, 0xFF);

        var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(new TextBlock { Text = glyph, Foreground = glyphBrush, FontSize = 13, FontWeight = FontWeights.Bold });

        var text = new StackPanel();
        text.Children.Add(new TextBlock
        {
            Text = s.Title, TextWrapping = TextWrapping.Wrap, FontSize = 13,
            FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = s.Done ? B(0x90, 0xFF, 0xFF, 0xFF) : current ? Brushes.White : B(0xB0, 0xFF, 0xFF, 0xFF),
        });
        if (current && !string.IsNullOrWhiteSpace(s.Detail))
            text.Children.Add(new TextBlock
            {
                Text = s.Detail, TextWrapping = TextWrapping.Wrap, FontSize = 12,
                Foreground = B(0xC8, 0xFF, 0xFF, 0xFF), Margin = new Thickness(0, 2, 0, 0),
            });
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        return row;
    }

    // ===================== thinking bubble =====================

    private Border? _thinking;

    public void ShowThinking(bool on, string label = "Thinking")
    {
        if (!on)
        {
            if (_thinking != null) CursorLayer.Children.Remove(_thinking);
            _thinking = null;
            return;
        }
        if (_thinking != null) return;

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock
        {
            Text = label, Foreground = Brushes.White, FontSize = 12.5, FontWeight = FontWeights.SemiBold,
            FontFamily = new FontFamily("Segoe UI"), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        for (int i = 0; i < 3; i++)
        {
            var dot = new Ellipse { Width = 5, Height = 5, Fill = Brushes.White, Margin = new Thickness(1.5, 2, 1.5, 0) };
            dot.BeginAnimation(OpacityProperty, new DoubleAnimation(0.25, 1, TimeSpan.FromMilliseconds(450))
            {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(150 * i),
            });
            row.Children.Add(dot);
        }
        _thinking = new Border
        {
            Background = B(0xE6, 0x17, 0x17, 0x1C), BorderBrush = B(0x40, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 4, 10, 5), Child = row,
        };
        CursorLayer.Children.Add(_thinking);
        PlaceThinking();
    }

    private void PlaceThinking()
    {
        if (_thinking == null) return;
        Canvas.SetLeft(_thinking, Math.Min(CursorAt.X + 26, ActualWidth - 140));
        Canvas.SetTop(_thinking, Math.Min(CursorAt.Y + 24, ActualHeight - 40));
    }
}
