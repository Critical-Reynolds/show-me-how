using System.Windows;
using static ShowMeHow.HumanMotion;

namespace ShowMeHow;

/// <summary>
/// Hand-drawn shape generators. Each returns strokes (lists of points, in drawing order) with the small
/// wobbles, overshoots and unclosed ends of a real pen, so nothing looks machine-perfect.
/// </summary>
public static class Sketch
{
    public static List<List<Point>> Ellipse(Rect r)
    {
        double pad = 9;
        double rx = Math.Max(r.Width / 2 + pad, 18), ry = Math.Max(r.Height / 2 + pad, 15);
        if (rx > ry * 4) ry = rx / 4;
        if (ry > rx * 4) rx = ry / 4;
        var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);

        double a0 = Rand(-2.7, -2.0);                 // people tend to start near ten o'clock
        double sweep = Math.PI * 2 * Rand(1.06, 1.14); // and overshoot the start
        double tilt = Rand(-0.07, 0.07), phase = Rand(0, Math.PI * 2);
        double cos = Math.Cos(tilt), sin = Math.Sin(tilt);

        const int n = 84;
        var pts = new List<Point>(n + 1);
        for (int i = 0; i <= n; i++)
        {
            double u = (double)i / n, a = a0 + sweep * u;
            double k = 0.97 + 0.035 * Math.Sin(3 * a + phase) + 0.06 * u; // drift so the ends don't meet
            double x = rx * k * Math.Cos(a), y = ry * k * Math.Sin(a);
            pts.Add(new Point(c.X + x * cos - y * sin, c.Y + x * sin + y * cos));
        }
        return [pts];
    }

    public static List<List<Point>> Rectangle(Rect r)
    {
        double pad = 6;
        Point J(Point p) => new(p.X + Rand(-1.6, 1.6), p.Y + Rand(-1.6, 1.6));
        var tl = J(new Point(r.Left - pad, r.Top - pad));
        var tr = J(new Point(r.Right + pad, r.Top - pad));
        var br = J(new Point(r.Right + pad, r.Bottom + pad));
        var bl = J(new Point(r.Left - pad, r.Bottom + pad));
        return [Line(tl, tr), Line(tr, br), Line(br, bl), Line(bl, tl)];
    }

    public static List<List<Point>> Underline(Rect r)
    {
        var a = new Point(r.Left - 4, r.Bottom + 6);
        var b = new Point(r.Right + Rand(5, 10), r.Bottom + Rand(2, 6));
        var pts = new List<Point>();
        double bow = Rand(1.5, 3.5);
        for (int i = 0; i <= 28; i++)
        {
            double u = i / 28.0;
            pts.Add(new Point(a.X + (b.X - a.X) * u, a.Y + (b.Y - a.Y) * u - Math.Sin(Math.PI * u) * bow));
        }
        return [pts];
    }

    /// <summary>A highlighter swipe through the middle of the box. Use with a thick translucent pen.</summary>
    public static List<Point> Highlight(Rect r)
    {
        double y = r.Top + r.Height / 2 + Rand(-1, 1.5), phase = Rand(0, 6);
        var pts = new List<Point>();
        for (int i = 0; i <= 30; i++)
        {
            double u = i / 30.0;
            pts.Add(new Point(r.Left - 5 + (r.Width + 10) * u, y + 0.9 * Math.Sin(u * 7 + phase) - u * Rand(0, 1)));
        }
        return pts;
    }

    public static double HighlightThickness(Rect r) => Math.Clamp(r.Height * 0.95, 12, 30);

    /// <summary>An arrow coming in from open space towards the box. Returns the strokes and where the arrow starts.</summary>
    public static (List<List<Point>> Strokes, Point Tail) Arrow(Rect r, Size screen)
    {
        var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        int dx = c.X < screen.Width / 2 ? 1 : -1, dy = c.Y < screen.Height / 2 ? 1 : -1;
        var tail = c + new Vector(dx * (r.Width / 2 + Rand(95, 125)), dy * (r.Height / 2 + Rand(60, 85)));
        var tip = c + new Vector(dx * (r.Width / 2 + 7), dy * (r.Height / 2 + 5));
        return (ArrowStrokes(tail, tip), tail);
    }

    /// <summary>A hand-drawn arrow between two points (shaft, then a single-stroke head).</summary>
    public static List<List<Point>> ArrowStrokes(Point tail, Point tip)
    {
        var d = tip - tail;
        double len = Math.Max(d.Length, 1);
        var n = new Vector(-d.Y / len, d.X / len);
        var ctrl = tail + d * 0.5 + n * Rand(12, 26) * Sign();

        var shaft = new List<Point>();
        for (int i = 0; i <= 30; i++)
        {
            double t = i / 30.0, u = 1 - t;
            shaft.Add(new Point(
                u * u * tail.X + 2 * u * t * ctrl.X + t * t * tip.X,
                u * u * tail.Y + 2 * u * t * ctrl.Y + t * t * tip.Y));
        }

        var last = shaft[^1] - shaft[^4];
        last.Normalize();
        double head = Math.Clamp(len * 0.18, 11, 17);
        var h1 = tip - Rotate(last, 0.5) * head;
        var h2 = tip - Rotate(last, -0.5) * head;
        var headStroke = new List<Point>();
        headStroke.AddRange(Line(h1, tip, extend: false));
        headStroke.AddRange(Line(tip, h2, extend: false).Skip(1));
        return [shaft, headStroke];
    }

    public static List<List<Point>> CheckMark(Point c, double size)
    {
        var a = c + new Vector(-size * 0.45, 0);
        var b = c + new Vector(-size * 0.12, size * 0.32);
        var e = c + new Vector(size * 0.5, -size * 0.45);
        var pts = Line(a, b, extend: false);
        pts.AddRange(Line(b, e, extend: false).Skip(1));
        return [pts];
    }

    /// <summary>A slightly bowed line, extended a little past both ends the way a quick pen stroke is.</summary>
    public static List<Point> Line(Point a, Point b, bool extend = true)
    {
        var d = b - a;
        double len = Math.Max(d.Length, 1);
        var dir = d / len;
        var perp = new Vector(-dir.Y, dir.X);
        var start = extend ? a - dir * Rand(1, 4) : a;
        var end = extend ? b + dir * Rand(3, 7) : b;
        double bow = Rand(-1.8, 1.8);
        int n = Math.Max(8, (int)(len / 6));
        var pts = new List<Point>(n + 1);
        for (int i = 0; i <= n; i++)
        {
            double u = (double)i / n;
            pts.Add(start + (end - start) * u + perp * Math.Sin(Math.PI * u) * bow);
        }
        return pts;
    }

    private static Vector Rotate(Vector v, double a) =>
        new(v.X * Math.Cos(a) - v.Y * Math.Sin(a), v.X * Math.Sin(a) + v.Y * Math.Cos(a));
}
