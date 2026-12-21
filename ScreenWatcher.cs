using System.Runtime.InteropServices;
using System.Windows.Threading;
using SD = System.Drawing;
using SDI = System.Drawing.Imaging;

namespace ShowMeHow;

/// <summary>
/// A cheap local watcher that notices when the screen changes and when it has settled again, so the tutor can
/// look as soon as a window has finished reacting instead of waiting a fixed time. About 8 times a second it
/// copies the primary monitor and compares a 160×90 grid of sample points with the previous frame.
/// Nothing leaves the PC; it only runs while armed.
/// </summary>
public sealed class ScreenWatcher : IDisposable
{
    /// <summary>The screen started changing (raised once per burst of change).</summary>
    public event Action? Changed;
    /// <summary>After a change, the screen has been still for a few frames.</summary>
    public event Action? Settled;

    private const int GridW = 160, GridH = 90;
    private const int FrameMs = 120;
    private const int PixelDelta = 18;      // luminance difference that counts as a changed sample
    private const int ChangedSamples = 25;  // samples that must change for a frame to count as "changing"
    private const int StableFrames = 3;     // ~360 ms of stillness = settled

    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly Timer _timer;
    private readonly object _gate = new();
    private SD.Bitmap? _frame;
    private byte[]? _prev;
    private bool _armed, _moving, _busy;
    private int _stable;
    private long _ignoreUntil;

    public ScreenWatcher()
    {
        _timer = new Timer(_ => Tick(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>True if the screen has changed since the watcher was last armed.</summary>
    public bool ChangedSinceArm { get; private set; }

    /// <summary>Starts watching from the current screen as the baseline.</summary>
    public void Arm()
    {
        lock (_gate)
        {
            _prev = null;
            _moving = false;
            _stable = 0;
            ChangedSinceArm = false;
            _armed = true;
        }
        _timer.Change(0, FrameMs);
    }

    public void Disarm()
    {
        lock (_gate) _armed = false;
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Ignore the screen for a moment (our own cursor animating), then take a fresh baseline.</summary>
    public void IgnoreFor(TimeSpan t)
    {
        lock (_gate)
        {
            _ignoreUntil = Environment.TickCount64 + (long)t.TotalMilliseconds;
            _prev = null;
        }
    }

    private void Tick()
    {
        lock (_gate)
        {
            if (!_armed || _busy) return;
            _busy = true;
        }
        try
        {
            var sample = Sample();
            bool raiseChanged = false, raiseSettled = false;
            lock (_gate)
            {
                if (!_armed) return;
                if (Environment.TickCount64 < _ignoreUntil) { _prev = null; return; }
                if (_prev == null) { _prev = sample; return; }

                int diff = 0;
                for (int i = 0; i < sample.Length; i++)
                    if (Math.Abs(sample[i] - _prev[i]) > PixelDelta) diff++;
                _prev = sample;

                if (diff >= ChangedSamples)
                {
                    if (!_moving) raiseChanged = true;
                    _moving = true;
                    _stable = 0;
                    ChangedSinceArm = true;
                }
                else if (_moving && ++_stable >= StableFrames)
                {
                    _moving = false;
                    raiseSettled = true;
                }
            }
            if (raiseChanged) _ui.BeginInvoke(() => Changed?.Invoke());
            if (raiseSettled) _ui.BeginInvoke(() => Settled?.Invoke());
        }
        catch
        {
            // A failed capture (secure desktop, display change) just skips a frame.
        }
        finally
        {
            lock (_gate) _busy = false;
        }
    }

    /// <summary>Copies the primary monitor and reads the luminance at a 160×90 grid of points.</summary>
    private byte[] Sample()
    {
        var (w, h) = Native.PrimaryScreenSize();
        if (_frame == null || _frame.Width != w || _frame.Height != h)
        {
            _frame?.Dispose();
            _frame = new SD.Bitmap(w, h, SDI.PixelFormat.Format32bppRgb);
        }
        using (var g = SD.Graphics.FromImage(_frame))
            g.CopyFromScreen(0, 0, 0, 0, new SD.Size(w, h));

        var data = _frame.LockBits(new SD.Rectangle(0, 0, w, h), SDI.ImageLockMode.ReadOnly, SDI.PixelFormat.Format32bppRgb);
        try
        {
            var result = new byte[GridW * GridH];
            var row = new byte[data.Stride];
            for (int gy = 0; gy < GridH; gy++)
            {
                int y = (int)((gy + 0.5) * h / GridH);
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, data.Stride);
                for (int gx = 0; gx < GridW; gx++)
                {
                    int x = (int)((gx + 0.5) * w / GridW) * 4;
                    // BGRA -> rough luminance
                    result[gy * GridW + gx] = (byte)((row[x] * 29 + row[x + 1] * 150 + row[x + 2] * 77) >> 8);
                }
            }
            return result;
        }
        finally
        {
            _frame.UnlockBits(data);
        }
    }

    public void Dispose()
    {
        Disarm();
        _timer.Dispose();
        _frame?.Dispose();
    }
}
