using System.Diagnostics;
using System.Globalization;

namespace WinConvert.Core.Video;

public static class FfmpegRunner
{
    private static readonly HashSet<Process> Running = [];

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

    public sealed record Result(int ExitCode, string Errors, List<string> Output);

    public static async Task<Result> RunAsync(
        string ffmpegPath, IEnumerable<string> args, double totalSeconds, Action<double>? progress,
        CancellationToken ct, bool captureStderrLines = false, ProcessPriorityClass priority = ProcessPriorityClass.BelowNormal,
        string? workingDirectory = null)
    {
        var psi = new ProcessStartInfo(ffmpegPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        if (workingDirectory is not null) psi.WorkingDirectory = workingDirectory;
        foreach (var a in args) psi.ArgumentList.Add(a);

        var errors = new Queue<string>();
        var allErrors = new List<string>();
        var totalUs = totalSeconds * 1_000_000;
        using var p = new Process { StartInfo = psi };
        p.ErrorDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            lock (errors)
            {
                if (captureStderrLines) allErrors.Add(e.Data);
                errors.Enqueue(e.Data);
                if (errors.Count > 40) errors.Dequeue();
            }
        };
        p.OutputDataReceived += (_, e) =>
        {
            var line = e.Data;
            if (line is null || progress is null) return;
            if (line.StartsWith("out_time_us=", StringComparison.Ordinal) && totalUs > 0 &&
                long.TryParse(line.AsSpan(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out var us))
                progress(Math.Clamp(us / totalUs, 0, 1));
            else if (line == "progress=end")
                progress(1);
        };

        p.Start();
        lock (Running) Running.Add(p);
        try { p.PriorityClass = priority; } catch (InvalidOperationException) { }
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
        p.WaitForExit();
        string text;
        lock (errors) text = string.Join('\n', errors);
        return new Result(p.ExitCode, text, allErrors);
    }
}
