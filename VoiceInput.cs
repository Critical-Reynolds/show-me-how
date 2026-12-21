using System.Text;
using System.Text.RegularExpressions;
using NAudio.Wave;
using Whisper.net;
using Whisper.net.Ggml;

namespace ShowMeHow;

/// <summary>
/// Local speech-to-text with Whisper (via Whisper.net). Records from the default microphone until the speaker
/// goes quiet, then transcribes on this PC; no audio leaves the machine.
/// </summary>
public sealed class VoiceInput : IDisposable
{
    private WhisperFactory? _factory;
    private CancellationTokenSource? _listenCts;

    /// <summary>English "base" model, 5-bit quantised: about 60 MB, quick on a CPU.</summary>
    public static string ModelPath =>
        System.IO.Path.Combine(Settings.Dir, "models", "ggml-base.en-q5_1.bin");

    public bool ModelReady => File.Exists(ModelPath);
    public bool IsListening => _listenCts != null;

    /// <summary>Downloads the Whisper model once. Only called after the user agrees to it in the pill.</summary>
    public async Task DownloadModelAsync(Action<string> status, CancellationToken ct)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ModelPath)!);
        var part = ModelPath + ".part";
        await using (var src = await WhisperGgmlDownloader.Default.GetGgmlModelAsync(GgmlType.BaseEn, QuantizationType.Q5_1, ct))
        await using (var dst = File.Create(part))
        {
            var buf = new byte[1 << 16];
            long total = 0, lastReport = 0;
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                total += n;
                if (total - lastReport > 2_000_000)
                {
                    lastReport = total;
                    status($"Downloading the voice model… {total / 1_000_000} MB");
                }
            }
        }
        File.Move(part, ModelPath, overwrite: true);
    }

    public void Cancel() => _listenCts?.Cancel();

    /// <summary>Listens until the speaker stops (or nothing is said), then returns the transcript ("" if none).</summary>
    public async Task<string> ListenAndTranscribeAsync(Action<string> status)
    {
        _listenCts?.Cancel();
        var cts = _listenCts = new CancellationTokenSource();
        try
        {
            var samples = await RecordAsync(status, cts.Token);
            if (samples.Length == 0) return "";

            status("Transcribing…");
            var path = ModelPath;
            return await Task.Run(async () =>
            {
                _factory ??= WhisperFactory.FromPath(path);
                using var proc = _factory.CreateBuilder().WithLanguage("en").Build();
                var sb = new StringBuilder();
                await foreach (var seg in proc.ProcessAsync(samples, cts.Token))
                    sb.Append(seg.Text);
                // Whisper marks non-speech like [BLANK_AUDIO] or (music); drop those.
                var text = Regex.Replace(sb.ToString(), @"\[[^\]]*\]|\([^)]*\)", " ");
                return Regex.Replace(text, @"\s+", " ").Trim();
            }, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return "";
        }
        finally
        {
            if (_listenCts == cts) _listenCts = null;
        }
    }

    private static Task<float[]> RecordAsync(Action<string> status, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<float[]>();
        var samples = new List<float>(16000 * 10);
        var wave = new WaveIn { WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 50 };

        double noise = 0; int noiseFrames = 0;
        bool speaking = false;
        int totalMs = 0, speechMs = 0, silenceMs = 0;
        bool finished = false;

        void Finish(bool keep)
        {
            if (finished) return;
            finished = true;
            try { wave.StopRecording(); } catch { /* already stopped */ }
            tcs.TrySetResult(keep && speechMs >= 200 ? samples.ToArray() : []);
        }

        wave.DataAvailable += (_, e) =>
        {
            if (finished) return;
            int count = e.BytesRecorded / 2;
            double sum = 0;
            for (int i = 0; i < count; i++)
            {
                float s = BitConverter.ToInt16(e.Buffer, i * 2) / 32768f;
                samples.Add(s);
                sum += s * s;
            }
            double rms = count > 0 ? Math.Sqrt(sum / count) : 0;
            int ms = count / 16;
            totalMs += ms;

            if (totalMs <= 300) { noise += rms; noiseFrames++; return; } // learn the room's background level
            double floor = noiseFrames > 0 ? noise / noiseFrames : 0.005;
            double threshold = Math.Max(0.015, floor * 2.8);

            if (rms > threshold)
            {
                if (!speaking) status("Listening…");
                speaking = true;
                speechMs += ms;
                silenceMs = 0;
            }
            else if (speaking)
            {
                silenceMs += ms;
                if (silenceMs >= 1100 && speechMs >= 250) Finish(true);
            }

            if (!speaking && totalMs > 7000) Finish(false);   // nothing said
            if (totalMs > 20000) Finish(true);                // long enough
        };
        wave.RecordingStopped += (_, e) =>
        {
            wave.Dispose();
            if (e.Exception != null) tcs.TrySetException(e.Exception);
            else tcs.TrySetResult([]);
        };

        ct.Register(() => Finish(false));
        status("Listening… speak now");
        wave.StartRecording();
        return tcs.Task;
    }

    public void Dispose()
    {
        _listenCts?.Cancel();
        _factory?.Dispose();
    }
}
