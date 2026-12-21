using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace ShowMeHow;

/// <summary>Maths for movement that looks like a person's hand rather than a robot's.</summary>
public static class HumanMotion
{
    private static readonly Random R = new();

    public static double Rand(double a, double b) => a + R.NextDouble() * (b - a);
    public static int Sign() => R.Next(2) == 0 ? -1 : 1;

    /// <summary>
    /// Minimum-jerk position profile: how real arm movements speed up and slow down
    /// (smooth start, peak speed mid-way, gentle landing).
    /// </summary>
    public static double MinJerk(double t) => t * t * t * (10 + t * (-15 + 6 * t));

    /// <summary>Fitts's-law style duration in seconds: far targets take longer, but not linearly.</summary>
    public static double Duration(double distance) =>
        (0.24 + 0.105 * Math.Log2(distance / 10 + 1)) * Rand(0.9, 1.12);

    public static Point Bezier(Point p0, Point p1, Point p2, Point p3, double t)
    {
        double u = 1 - t;
        double a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
        return new Point(
            a * p0.X + b * p1.X + c * p2.X + d * p3.X,
            a * p0.Y + b * p1.Y + c * p2.Y + d * p3.Y);
    }

    /// <summary>Control points for a gently arced path (hands move in arcs, not straight lines).</summary>
    public static (Point C1, Point C2) Controls(Point a, Point b)
    {
        var d = b - a;
        double len = d.Length;
        var n = len > 0 ? new Vector(-d.Y / len, d.X / len) : new Vector(0, 0);
        int side = Sign();
        double bend = Math.Min(len, 900);
        var c1 = a + d * Rand(0.2, 0.35) + n * bend * side * Rand(0.04, 0.16);
        var c2 = a + d * Rand(0.65, 0.85) + n * bend * side * Rand(0.0, 0.08);
        return (c1, c2);
    }
}

/// <summary>Frame-by-frame animation on WPF's render loop, awaitable and cancellable.</summary>
public static class Frames
{
    public static Task Animate(double seconds, Action<double> step, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource();
        if (ct.IsCancellationRequested) { tcs.SetCanceled(ct); return tcs.Task; }

        var sw = Stopwatch.StartNew();
        EventHandler? handler = null;
        handler = (_, _) =>
        {
            if (ct.IsCancellationRequested)
            {
                CompositionTarget.Rendering -= handler;
                tcs.TrySetCanceled(ct);
                return;
            }
            double t = Math.Min(1, sw.Elapsed.TotalSeconds / Math.Max(0.001, seconds));
            step(t);
            if (t >= 1)
            {
                CompositionTarget.Rendering -= handler;
                tcs.TrySetResult();
            }
        };
        CompositionTarget.Rendering += handler;
        return tcs.Task;
    }
}
