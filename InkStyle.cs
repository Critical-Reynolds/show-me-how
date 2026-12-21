using System.Windows;
using System.Windows.Media;

namespace ShowMeHow;

/// <summary>
/// How a mark is drawn: pen colour, size and angle. Claude picks these per turn, so annotations vary like a real
/// teacher's: any direction (a full 360°), small for tight spots, big for emphasis, colours that stand out.
/// </summary>
public sealed class InkStyle
{
    public Color Color { get; init; } = Palette["blue"];
    /// <summary>small, medium or large.</summary>
    public string Size { get; init; } = "medium";
    /// <summary>Degrees, clockwise. Applies to handwriting and to the shape around the target.</summary>
    public double Angle { get; init; }

    public static readonly Dictionary<string, Color> Palette = new()
    {
        ["blue"] = Color.FromRgb(0x3B, 0x8B, 0xFF),
        ["red"] = Color.FromRgb(0xFF, 0x45, 0x3A),
        ["yellow"] = Color.FromRgb(0xFF, 0xD6, 0x0A),
        ["green"] = Color.FromRgb(0x30, 0xD1, 0x58),
        ["orange"] = Color.FromRgb(0xFF, 0x9F, 0x0A),
        ["purple"] = Color.FromRgb(0xBF, 0x5A, 0xF2),
        ["pink"] = Color.FromRgb(0xFF, 0x37, 0x8F),
        ["white"] = Color.FromRgb(0xF5, 0xF5, 0xF7),
    };

    public static string[] ColorNames => Palette.Keys.ToArray();

    public static InkStyle Default { get; } = new();

    public static InkStyle From(string? color, string? size, double angle) => new()
    {
        Color = color != null && Palette.TryGetValue(color.ToLowerInvariant(), out var c) ? c : Palette["blue"],
        Size = size is "small" or "large" ? size : "medium",
        Angle = double.IsFinite(angle) ? ((angle % 360) + 540) % 360 - 180 : 0,
    };

    public Brush Pen => Freeze(new SolidColorBrush(Color));

    /// <summary>Highlighter: the same hue, translucent. Yellow stays the classic highlighter yellow.</summary>
    public Brush Highlighter => Freeze(new SolidColorBrush(Color.FromArgb(0x8C, Color.R, Color.G, Color.B)));

    public double PenWidth => Size switch { "small" => 2.2, "large" => 4.2, _ => 2.9 };
    public double TextSize => Size switch { "small" => 24, "large" => 48, _ => 34 };

    private static Brush Freeze(Brush b) { b.Freeze(); return b; }

    /// <summary>Rotates points about a centre by <see cref="Angle"/>.</summary>
    public List<Point> Rotate(List<Point> pts, Point centre)
    {
        if (Math.Abs(Angle) < 0.01) return pts;
        double a = Angle * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
        return pts.Select(p =>
        {
            double x = p.X - centre.X, y = p.Y - centre.Y;
            return new Point(centre.X + x * cos - y * sin, centre.Y + x * sin + y * cos);
        }).ToList();
    }
}
