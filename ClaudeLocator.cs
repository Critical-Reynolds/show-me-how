namespace ShowMeHow;

/// <summary>Where Claude found the element, in screenshot pixels.</summary>
public sealed record LocateResult(bool Found, int X, int Y, string Label, double Seconds);

/// <summary>Asks Claude to find one UI element in a screenshot (used by the "locate" test mode).</summary>
public static class ClaudeLocator
{
    private const string Schema =
        """{"type":"object","properties":{"found":{"type":"boolean"},"x":{"type":"integer"},"y":{"type":"integer"},"label":{"type":"string"}},"required":["found","x","y","label"]}""";

    public static async Task<LocateResult> LocateAsync(Screenshot shot, string target, string? model = null, CancellationToken ct = default)
    {
        var prompt =
            $"Read the image {System.IO.Path.GetFileName(shot.Path)} in the current directory. It is a {shot.ImageWidth}x{shot.ImageHeight} " +
            $"screenshot of a computer screen. Find this UI element: {target}. " +
            $"Reply with the pixel coordinates (in that {shot.ImageWidth}x{shot.ImageHeight} image) of the centre " +
            "of the element, where a user should click, and a short label for it. " +
            "If it is not visible, set found=false and x=y=0.";

        var (a, secs) = await ClaudeRunner.RunAsync(
            prompt, Schema, model, System.IO.Path.GetDirectoryName(shot.Path)!, TimeSpan.FromMinutes(2), ct);

        return new LocateResult(
            a.GetProperty("found").GetBoolean(),
            a.GetProperty("x").GetInt32(),
            a.GetProperty("y").GetInt32(),
            a.TryGetProperty("label", out var l) ? l.GetString() ?? "" : "",
            secs);
    }
}
