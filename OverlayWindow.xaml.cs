using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace ShowMeHow;

/// <summary>
/// A fully transparent, topmost window covering the primary monitor.
/// It never takes focus and every click and keystroke passes straight through it.
/// The cursor, ink and step panel live in the partial files OverlayInk.cs and OverlayHud.cs.
/// </summary>
public partial class OverlayWindow : Window
{
    public OverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => MakeClickThroughAndCover();
    }

    private void MakeClickThroughAndCover()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
        ex |= Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
        Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));

        // Position in physical pixels so the window exactly covers the primary monitor whatever the DPI.
        var (w, h) = Native.PrimaryScreenSize();
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, w, h, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
    }

    // ---------- coordinates ----------

    internal DpiScale Dpi => VisualTreeHelper.GetDpi(this);

    /// <summary>Converts physical screen pixels (primary monitor) to this window's DIPs.</summary>
    public Point ToDip(double physX, double physY) => new(physX / Dpi.DpiScaleX, physY / Dpi.DpiScaleY);

    public Rect ToDip(Rect phys) =>
        new(phys.X / Dpi.DpiScaleX, phys.Y / Dpi.DpiScaleY, phys.Width / Dpi.DpiScaleX, phys.Height / Dpi.DpiScaleY);

    public Size ScreenDip => new(ActualWidth, ActualHeight);

    /// <summary>The real mouse position, in DIPs.</summary>
    public Point RealMouseDip()
    {
        Native.GetCursorPos(out var p);
        return ToDip(p.X, p.Y);
    }

    // ---------- screenshots ----------

    /// <summary>
    /// Screenshots the primary monitor without our own drawings in it, by hiding the overlay for a moment.
    /// (Windows' capture exclusion, SetWindowDisplayAffinity, is ignored for layered windows like this one:
    /// tested on Windows 10 22H2, the overlay still appeared in screenshots.)
    /// </summary>
    public async Task<Screenshot> CaptureAsync(string dir)
    {
        double old = Opacity;
        Opacity = 0;
        await Task.Delay(90);
        try { return ScreenCapture.CapturePrimary(dir); }
        finally { Opacity = old; }
    }

    // ---------- simple marks (test modes) ----------

    public void ClearMarks() => Layer.Children.Clear();

    /// <summary>Draws a pulsing target dot, with an optional label, at a physical-pixel screen point.</summary>
    public void ShowDot(double physX, double physY, string? label = null)
    {
        var p = ToDip(physX, physY);
        var red = new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x30));

        var ring = new Ellipse
        {
            Width = 44, Height = 44, Stroke = red, StrokeThickness = 3,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(1, 1),
        };
        Canvas.SetLeft(ring, p.X - 22);
        Canvas.SetTop(ring, p.Y - 22);

        var dot = new Ellipse { Width = 14, Height = 14, Fill = red, Stroke = Brushes.White, StrokeThickness = 2 };
        Canvas.SetLeft(dot, p.X - 7);
        Canvas.SetTop(dot, p.Y - 7);

        Layer.Children.Add(ring);
        Layer.Children.Add(dot);

        var pulse = new DoubleAnimation(0.7, 1.25, TimeSpan.FromMilliseconds(800))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        var st = (ScaleTransform)ring.RenderTransform;
        st.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);

        if (!string.IsNullOrWhiteSpace(label))
        {
            var pill = MakePill(label);
            Canvas.SetLeft(pill, p.X + 28);
            Canvas.SetTop(pill, p.Y - 16);
            Layer.Children.Add(pill);
        }
    }

    /// <summary>Shows a message pill centred near the top of the screen.</summary>
    public void ShowStatus(string text)
    {
        var pill = MakePill(text);
        pill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(pill, Math.Max(10, (ActualWidth - pill.DesiredSize.Width) / 2));
        Canvas.SetTop(pill, 40);
        Layer.Children.Add(pill);
    }

    private Border? _toast;
    private int _toastId;

    /// <summary>A message pill at the top of the screen that fades away by itself.</summary>
    public async void ShowToast(string text, double seconds = 4)
    {
        if (_toast != null) Layer.Children.Remove(_toast);
        int id = ++_toastId;
        var pill = MakePill(text);
        pill.MaxWidth = Math.Min(900, ActualWidth - 40);
        pill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(pill, Math.Max(10, (ActualWidth - pill.DesiredSize.Width) / 2));
        Canvas.SetTop(pill, 36);
        Layer.Children.Add(pill);
        _toast = pill;
        pill.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        if (id != _toastId) return;
        pill.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(400)));
        await Task.Delay(450);
        if (id == _toastId) { Layer.Children.Remove(pill); _toast = null; }
    }

    internal static Border MakePill(string text) => new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x16, 0x16, 0x1B)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(16),
        Padding = new Thickness(14, 6, 14, 7),
        Child = new TextBlock
        {
            Text = text,
            Foreground = Brushes.White,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        },
    };
}
