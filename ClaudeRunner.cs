using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace ShowMeHow;

/// <summary>Runs Claude Code in print mode (claude -p) with a JSON schema and returns the structured answer.</summary>
public static class ClaudeRunner
{
    /// <summary>
    /// Finds the claude CLI: the SHOWMEHOW_CLAUDE environment variable, then PATH, then the
    /// standard native install location.
    /// </summary>
    public static string? FindClaude()
    {
        var env = Environment.GetEnvironmentVariable("SHOWMEHOW_CLAUDE");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;

        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(';', StringSplitOptions.RemoveEmptyEntries))
            foreach (var name in new[] { "claude.exe", "claude.cmd" })
            {
                try
                {
                    var candidate = System.IO.Path.Combine(dir.Trim(), name);
                    if (File.Exists(candidate)) return candidate;
                }
                catch (ArgumentException) { /* malformed PATH entry */ }
            }

        var local = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "claude.exe");
        return File.Exists(local) ? local : null;
    }

    /// <param name="prompt">The whole prompt. Files Claude should read go in <paramref name="workDir"/>.</param>
    /// <param name="schema">JSON Schema the answer must match.</param>
    /// <param name="model">Model alias or ID; null or empty uses Claude Code's default.</param>
    public static async Task<(JsonElement Answer, double Seconds)> RunAsync(
        string prompt, string schema, string? model, string workDir, TimeSpan timeout, CancellationToken ct = default)
    {
        var claude = FindClaude() ?? throw new InvalidOperationException(
            "Couldn't find the claude CLI. Install Claude Code, or set SHOWMEHOW_CLAUDE to claude.exe's path.");

        var psi = new ProcessStartInfo(claude)
        {
            WorkingDirectory = workDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in new[]
                 {
                     "-p", prompt,
                     "--output-format", "json",
                     "--json-schema", schema,
                     "--tools", "Read",
                     "--allowedTools", "Read",
                     "--no-session-persistence",
                 })
            psi.ArgumentList.Add(a);
        if (!string.IsNullOrWhiteSpace(model))
        {
            psi.ArgumentList.Add("--model");
            psi.ArgumentList.Add(model);
        }

        var sw = Stopwatch.StartNew();
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Couldn't start claude.");
        proc.StandardInput.Close();

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        var stdoutTask = proc.StandardOutput.ReadToEndAsync(limit.Token);
        var stderrTask = proc.StandardError.ReadToEndAsync(limit.Token);
        try
        {
            await proc.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            try { proc.Kill(entireProcessTree: true); } catch { /* already gone */ }
            if (ct.IsCancellationRequested) throw;
            throw new TimeoutException($"Claude took longer than {timeout.TotalSeconds:0} seconds.");
        }
        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        sw.Stop();

        return (Parse(stdout, stderr), sw.Elapsed.TotalSeconds);
    }

    private static JsonElement Parse(string stdout, string stderr)
    {
        if (string.IsNullOrWhiteSpace(stdout))
            throw new InvalidOperationException("Claude returned nothing. " + stderr.Trim());

        using var doc = JsonDocument.Parse(stdout);
        var root = doc.RootElement;

        if (root.TryGetProperty("is_error", out var isErr) && isErr.ValueKind == JsonValueKind.True)
        {
            var msg = root.TryGetProperty("result", out var r) ? r.GetString() : "unknown error";
            throw new InvalidOperationException("Claude failed: " + msg);
        }

        // With --json-schema the answer arrives as structured_output; fall back to JSON inside the text result.
        if (root.TryGetProperty("structured_output", out var so) && so.ValueKind == JsonValueKind.Object)
            return so.Clone();

        var text = root.TryGetProperty("result", out var res) ? res.GetString() ?? "" : "";
        int start = text.IndexOf('{'), end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
            throw new InvalidOperationException("Claude gave no usable answer: " + text);
        using var inner = JsonDocument.Parse(text[start..(end + 1)]);
        return inner.RootElement.Clone();
    }
}
