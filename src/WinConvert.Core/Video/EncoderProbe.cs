using System.Diagnostics;

namespace WinConvert.Core.Video;

public static class EncoderProbe
{
    public static async Task<IReadOnlySet<string>> DetectAsync(string ffmpegPath, FfmpegCapabilities caps, CancellationToken ct = default)
    {
        var working = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tests = new List<Task<(string Name, bool Ok)>>();
        foreach (var e in VideoCatalog.Encoders.Where(e => caps.HasEncoder(e.FfmpegName)))
        {
            if (!e.IsHardware)
            {
                working.Add(e.FfmpegName);
                continue;
            }
            tests.Add(TestAsync(ffmpegPath, e, ct));
        }
        foreach (var (name, ok) in await Task.WhenAll(tests).ConfigureAwait(false))
            if (ok) working.Add(name);
        return working;
    }

    private static async Task<(string, bool)> TestAsync(string ffmpegPath, VideoEncoder e, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(ffmpegPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        var pixFmt = e.FfmpegName.Contains("qsv", StringComparison.Ordinal) ? "nv12" : "yuv420p";
        foreach (var a in new[]
                 {
                     "-hide_banner", "-nostdin", "-loglevel", "error", "-filter_complex", "color=c=gray:s=640x360:r=30:d=0.5",
                     "-frames:v", "10", "-pix_fmt", pixFmt, "-c:v", e.FfmpegName, "-f", "null", "-",
                 })
            psi.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(psi)!;
            _ = p.StandardOutput.ReadToEndAsync(ct);
            _ = p.StandardError.ReadToEndAsync(ct);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            try
            {
                await p.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(true); } catch (InvalidOperationException) { }
                return (e.FfmpegName, false);
            }
            return (e.FfmpegName, p.ExitCode == 0);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return (e.FfmpegName, false);
        }
    }
}
