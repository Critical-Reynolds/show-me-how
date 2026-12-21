using SD = System.Drawing;
using SDI = System.Drawing.Imaging;
using SDD = System.Drawing.Drawing2D;

namespace ShowMeHow;

/// <summary>A downscaled screenshot of the primary monitor, and the factor to map its pixels back to the screen.</summary>
public sealed record Screenshot(string Path, int ImageWidth, int ImageHeight, double ScaleToScreen);

public static class ScreenCapture
{
    /// <summary>
    /// Captures the primary monitor in physical pixels, scales it to <paramref name="width"/> wide
    /// (smaller images are faster for the model and give it a known coordinate space), and saves it as PNG.
    /// </summary>
    public static Screenshot CapturePrimary(string outDir, int width = 1280)
    {
        var (sw, sh) = Native.PrimaryScreenSize();
        Directory.CreateDirectory(outDir);

        using var full = new SD.Bitmap(sw, sh, SDI.PixelFormat.Format32bppArgb);
        using (var g = SD.Graphics.FromImage(full))
            g.CopyFromScreen(0, 0, 0, 0, new SD.Size(sw, sh));

        int height = (int)Math.Round(sh * (double)width / sw);
        using var small = new SD.Bitmap(width, height);
        using (var g = SD.Graphics.FromImage(small))
        {
            g.InterpolationMode = SDD.InterpolationMode.HighQualityBicubic;
            g.DrawImage(full, 0, 0, width, height);
        }

        var path = System.IO.Path.Combine(outDir, "screen.png");
        small.Save(path, SDI.ImageFormat.Png);
        return new Screenshot(path, width, height, (double)sw / width);
    }
}
