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
    /// <param name="web">Also let Claude use WebSearch and WebFetch.</param>
    /// <param name="onTool">Called (on a background thread) each time Claude uses a tool: the tool's name and its
    /// search query or URL. When given, Claude's progress is streamed so this can fire while it works.</param>
    public static async Task<(JsonElement Answer, double Seconds)> RunAsync(
        string prompt, string schema, string? model, string workDir, TimeSpan timeout, CancellationToken ct = default,
        bool web = false, Action<string, string>? onTool = null)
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
        bool stream = onTool != null;
        string tools = web ? "Read,WebSearch,WebFetch" : "Read";
        foreach (var a in new[]
                 {
                     "-p", prompt,
                     "--output-format", stream ? "stream-json" : "json",
                     "--json-schema", schema,
                     "--tools", tools,
                     "--allowedTools", tools,
                     "--no-session-persistence",
                 })
            psi.ArgumentList.Add(a);
        if (stream) psi.ArgumentList.Add("--verbose"); // print mode only streams with --verbose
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
        var stdoutTask = stream
            ? ReadStreamAsync(proc.StandardOutput, onTool!, limit.Token)
            : proc.StandardOutput.ReadToEndAsync(limit.Token);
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

    /// <summary>Reads stream-json lines, reporting tool use as it happens, and returns the final result line.</summary>
    private static async Task<string> ReadStreamAsync(StreamReader output, Action<string, string> onTool, CancellationToken ct)
    {
        string result = "";
        while (await output.ReadLineAsync(ct) is { } line)
        {
            if (line.Length == 0 || line[0] != '{') continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                var type = root.TryGetProperty("type", out var t) ? t.GetString() : null;
                if (type == "result") result = line;
                else if (type == "assistant") ReportTools(root, onTool);
            }
            catch (JsonException) { /* not a message line */ }
        }
        return result;
    }

    private static void ReportTools(JsonElement message, Action<string, string> onTool)
    {
        if (!message.TryGetProperty("message", out var m) || !m.TryGetProperty("content", out var content)
            || content.ValueKind != JsonValueKind.Array) return;
        foreach (var part in content.EnumerateArray())
        {
            if (!part.TryGetProperty("type", out var pt) || pt.GetString() != "tool_use") continue;
            var name = part.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            string detail = "";
            if (part.TryGetProperty("input", out var input) && input.ValueKind == JsonValueKind.Object)
                foreach (var key in new[] { "query", "url", "file_path" })
                    if (input.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String)
                    {
                        detail = v.GetString() ?? "";
                        break;
                    }
            try { onTool(name, detail); } catch { /* the UI callback must not break the run */ }
        }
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
