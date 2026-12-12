using System.Diagnostics;
using System.Globalization;

namespace WinAudio.Core;

public sealed class ConversionException(string message) : Exception(message);

/// <summary>Runs FFmpeg for one file and reports progress.</summary>
public sealed class AudioConverter(string ffmpegPath)
{
    private static readonly HashSet<Process> Running = [];

    /// <summary>Stops every FFmpeg process this app started (used when the app closes).</summary>
    public static void KillAll()
    {
        lock (Running)
        {
            foreach (var p in Running)
            {
                try { p.Kill(entireProcessTree: true); } catch (Exception) { }
            }
        }
    }

    /// <summary>
    /// Converts <paramref name="input"/> to <paramref name="output"/>. Writes to a temporary
    /// file first, so a failed or canceled run never leaves a half-written output behind.
    /// </summary>
    /// <param name="progress">Receives 0.0–1.0.</param>
    public async Task ConvertAsync(
        string input, string output, MediaInfo info, ConversionOptions options,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var dir = Path.GetDirectoryName(output)!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, $".{Path.GetFileName(output)}.{Environment.ProcessId}.{Guid.NewGuid():N}.partial");

        var psi = new ProcessStartInfo(ffmpegPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in FfmpegCommandBuilder.Build(input, temp, info, options))
            psi.ArgumentList.Add(a);

        var errors = new Queue<string>();
        var totalUs = info.Duration?.TotalMicroseconds ?? 0;

        try
        {
            using var p = new Process { StartInfo = psi };
            p.ErrorDataReceived += (_, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                lock (errors)
                {
                    errors.Enqueue(e.Data);
                    if (errors.Count > 40) errors.Dequeue();
                }
            };
            p.OutputDataReceived += (_, e) =>
            {
                // -progress writes key=value lines; out_time_us is the encoded position.
                var line = e.Data;
                if (line is null || progress is null) return;
                if (line.StartsWith("out_time_us=", StringComparison.Ordinal) && totalUs > 0 &&
                    long.TryParse(line.AsSpan(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out var us))
                {
                    progress.Report(Math.Clamp(us / totalUs, 0, 1));
                }
                else if (line == "progress=end")
                {
                    progress.Report(1);
                }
            };

            p.Start();
            lock (Running) Running.Add(p);
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (InvalidOperationException) { }
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();

            try
            {
                await p.WaitForExitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                await p.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                throw;
            }
            finally
            {
                lock (Running) Running.Remove(p);
            }
            p.WaitForExit(); // flush redirected streams

            if (p.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length == 0)
            {
                string msg;
                lock (errors) msg = string.Join('\n', errors);
                var cleaned = FfmpegErrors.Clean(msg, p.ExitCode);
                if (msg.Contains("Could not open encoder", StringComparison.OrdinalIgnoreCase) ||
                    msg.Contains("Error while opening encoder", StringComparison.OrdinalIgnoreCase))
                {
                    cleaned = $"The {options.Format.Name} encoder doesn't accept these settings for this file. " +
                              "Try another quality, sample rate or channel setting." +
                              (cleaned.Length > 0 ? $"{Environment.NewLine}FFmpeg: {cleaned}" : "");
                }
                throw new ConversionException(cleaned);
            }

            File.Move(temp, output, overwrite: true);
            progress?.Report(1);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}

public static class FfmpegErrors
{
    /// <summary>Shortens FFmpeg's stderr to the lines a user can act on.</summary>
    public static string Clean(string stderr, int exitCode = 0)
    {
        var lines = stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => !l.StartsWith("Conversion failed", StringComparison.OrdinalIgnoreCase)
                        && !l.Contains("Task finished with error code", StringComparison.Ordinal)
                        && !l.Contains("Terminating thread with return code", StringComparison.Ordinal)
                        && !l.Contains("Could not open encoder before EOF", StringComparison.Ordinal))
            .Select(l => l.StartsWith('[') && l.IndexOf("] ", StringComparison.Ordinal) is int i and > 0 ? l[(i + 2)..] : l)
            .Distinct()
            .TakeLast(4)
            .ToList();
        if (lines.Count == 0)
            return exitCode == 0 ? "FFmpeg produced no output." : $"FFmpeg exited with code {exitCode}.";
        return string.Join(Environment.NewLine, lines);
    }
}
