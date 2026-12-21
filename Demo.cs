using System.Windows;

namespace ShowMeHow;

/// <summary>A scripted show of everything the cursor can do, for checking the look without Claude.</summary>
public static class Demo
{
    public static async Task RunAsync(OverlayWindow ov)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var ct = cts.Token;
        double W = ov.ActualWidth, H = ov.ActualHeight;

        ov.ShowCursor(ov.RealMouseDip());
        ov.UpdateHud(new Lesson
        {
            Goal = "Make a pirate chest in Blender",
            Current = 2,
            Steps =
            [
                new() { Title = "Start with the default cube", Done = true },
                new() { Title = "Scale it into a box shape", Done = true },
                new() { Title = "Add a loop cut for the lid", Detail = "Press Ctrl+R over the box and click to place the cut." },
                new() { Title = "Separate the lid" },
                new() { Title = "Bevel the edges" },
                new() { Title = "Add metal bands" },
            ],
        }, "Demo: no Claude calls in this mode.");

        try
        {
            var box1 = new Rect(W * 0.12, H * 0.22, 120, 34);
            await ov.WriteAsync("Click Add", box1, ct, InkStyle.From("blue", "medium", -6),
                new Point(box1.Right + 30, box1.Top - 4));
            await ov.DrawAnnotationAsync("circle", box1, ct, InkStyle.From("blue", "medium", -6));
            await ov.TapAsync(ct);
            await Task.Delay(500, ct);

            var box2 = new Rect(W * 0.42, H * 0.3, 260, 40);
            await ov.DrawAnnotationAsync("rectangle", box2, ct, InkStyle.From("red", "large", 8));
            await ov.WriteAsync("This panel!", box2, ct, InkStyle.From("red", "large", 8));
            await Task.Delay(400, ct);

            var box3 = new Rect(W * 0.15, H * 0.55, 300, 26);
            await ov.DrawAnnotationAsync("highlight", box3, ct, InkStyle.From("yellow", "medium", 0));
            await ov.DrawAnnotationAsync("underline", box3, ct, InkStyle.From("green", "small", 0));
            await ov.WriteAsync("small and tidy", box3, ct, InkStyle.From("green", "small", 0));
            await Task.Delay(400, ct);

            var box4 = new Rect(W * 0.7, H * 0.62, 70, 70);
            await ov.DrawAnnotationAsync("arrow", box4, ct, InkStyle.From("orange", "medium", 35));
            await ov.WriteAsync("Any angle", box4, ct, InkStyle.From("purple", "medium", -90),
                new Point(box4.Left - 70, box4.Bottom + 140));
            await Task.Delay(400, ct);

            await ov.DragDemoAsync(new Point(W * 0.45, H * 0.75), new Point(W * 0.6, H * 0.68), ct, InkStyle.From("pink", "small", 0));
            await ov.WriteAsync("Upside down too", new Rect(W * 0.5, H * 0.12, 10, 10), ct, InkStyle.From("white", "medium", 180),
                new Point(W * 0.62, H * 0.16));
            await Task.Delay(1500, ct);

            await ov.CelebrateAsync("All done!", ct);
            await Task.Delay(2500, ct);
            await ov.ClearInkAsync(ct);
            ov.HideCursor();
            await Task.Delay(400, ct);
        }
        catch (OperationCanceledException) { }
    }
}
