namespace WinConvert.Core.Video;

public enum Upscaler { Standard, RtxVsr }

public enum RtxVsrStatus { Checking, Available, TurnedOff, NotSupported }

public static class RtxVsr
{
    public const string SetupSteps =
        "1. Open the NVIDIA App and go to System ▸ Video.\n" +
        "2. Under RTX Video Enhancement, turn on Super Resolution (Auto quality is fine).\n" +
        "3. Come back and choose Check again.\n\n" +
        "Using the older NVIDIA Control Panel? It's under Video ▸ Adjust video image settings ▸ RTX video enhancement ▸ Super resolution.";

    public static string Describe(RtxVsrStatus status) => status switch
    {
        RtxVsrStatus.Available => "RTX Video Super Resolution is ready. WinConvert uses it whenever a video is made bigger.",
        RtxVsrStatus.TurnedOff => "Your NVIDIA graphics card supports RTX Video Super Resolution, but it's turned off in the NVIDIA App.",
        RtxVsrStatus.NotSupported => "RTX Video Super Resolution needs an NVIDIA GeForce RTX graphics card and a recent driver.",
        _ => "Checking for RTX Video Super Resolution…",
    };

    public static async Task<RtxVsrStatus> CheckAsync(string ffmpegPath, bool hasNvidiaGpu, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return RtxVsrStatus.NotSupported;
        async Task<string?> RenderAsync(string mode)
        {
            var args = new[]
            {
                "-hide_banner", "-nostdin", "-loglevel", "error", "-init_hw_device", "d3d11va=vsr", "-filter_hw_device", "vsr",
                "-filter_complex", $"testsrc2=s=640x360:r=24:d=0.2,format=nv12,hwupload,{Filter(1280, 720, 8, mode)},hwdownload,format=nv12",
                "-frames:v", "3", "-f", "framemd5", "-",
            };
            var lines = new List<string>();
            var result = await RunAsync(ffmpegPath, args, lines, ct).ConfigureAwait(false);
            return result == 0 && lines.Count > 0 ? string.Join('\n', lines.Where(l => !l.StartsWith('#'))) : null;
        }

        try
        {
            var standard = await RenderAsync("standard").ConfigureAwait(false);
            var nvidia = await RenderAsync("nvidia").ConfigureAwait(false);
            if (standard is null || nvidia is null) return RtxVsrStatus.NotSupported;
            if (standard != nvidia) return RtxVsrStatus.Available;
            return hasNvidiaGpu ? RtxVsrStatus.TurnedOff : RtxVsrStatus.NotSupported;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return RtxVsrStatus.NotSupported;
        }
    }

    public static string Filter(int width, int height, int bitDepth, string mode = "nvidia") =>
        $"scale_d3d11=width={width}:height={height}:format={(bitDepth > 8 ? "p010" : "nv12")}:mode={mode}";

    private static async Task<int> RunAsync(string ffmpegPath, IEnumerable<string> args, List<string> stdout, CancellationToken ct)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(ffmpegPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        var errTask = p.StandardError.ReadToEndAsync(ct);
        string? line;
        while ((line = await p.StandardOutput.ReadLineAsync(ct).ConfigureAwait(false)) is not null) stdout.Add(line);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        try { await p.WaitForExitAsync(timeout.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch (InvalidOperationException) { } return -1; }
        await errTask.ConfigureAwait(false);
        return p.ExitCode;
    }
}
