using System.Globalization;
using System.Text.RegularExpressions;

namespace WinConvert.Core.Video;

public sealed partial class VideoConverter(string ffmpegPath)
{
    public async Task<string?> ConvertAsync(
        string input, string output, MediaInfo info, VideoOptions options, VideoEncoder? encoder,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (info.Video is null) throw new ConversionException("This file has no video track.");
        var dir = Path.GetDirectoryName(output)!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, $".{Path.GetFileName(output)}.{Environment.ProcessId}.{Guid.NewGuid():N}.partial");
        var copy = options.Codec == VideoCodec.Copy || encoder is null;

        var crop = options.Crop switch
        {
            CropMode.Custom => options.CustomCrop,
            CropMode.Auto when !copy => await DetectCropAsync(input, info, ct).ConfigureAwait(false),
            _ => CropRect.Zero,
        };
        var externals = options.IncludeSubtitleFiles ? VideoCommandBuilder.FindSubtitleFiles(input) : [];
        var job = new VideoJob
        {
            Input = input, Output = temp, Info = info, Options = options, Encoder = encoder, Crop = crop,
            ExternalSubtitles = externals, HardwareDecode = options.HardwareDecoding && !copy,
        };
        var tracks = VideoCommandBuilder.PlanTracks(info, options, externals);
        var seconds = VideoCommandBuilder.ClipSeconds(info, options);
        string? burnFile = null;
        if (!copy && tracks.Burn is { IsText: true } burn && options.Start is { } start)
        {
            burnFile = Path.Combine(Path.GetTempPath(), $"winconvert-{Guid.NewGuid():N}.ass");
            var extract = new List<string> { "-hide_banner", "-nostdin", "-y", "-loglevel", "error", "-ss", VideoCommandBuilder.Seconds(start) };
            if (options.End is { } end) extract.AddRange(["-to", VideoCommandBuilder.Seconds(end)]);
            extract.AddRange(["-i", burn.ExternalPath ?? input, "-map", $"0:{(burn.ExternalPath is null ? burn.StreamIndex : 0)}", "-c:s", "ass", burnFile]);
            var r = await FfmpegRunner.RunAsync(ffmpegPath, extract, 0, null, ct).ConfigureAwait(false);
            if (r.ExitCode != 0 || !File.Exists(burnFile)) throw new ConversionException("Couldn't read the subtitles to burn in: " + FfmpegErrors.Clean(r.Errors, r.ExitCode));
            job = job with { BurnSubtitleFile = burnFile };
        }
        var twoPass = options.TwoPass && options.RateControl != RateControl.ConstantQuality && encoder is not null && VideoCatalog.SupportsTwoPass(encoder);

        try
        {
            if (twoPass)
            {
                var logDir = Path.Combine(Path.GetTempPath(), "WinConvert", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(logDir);
                try
                {
                    var log = Path.Combine(logDir, "pass");
                    await RunWithFallbackAsync(job with { Pass = 1, PassLogName = log }, seconds, p => progress?.Report(p / 2), ct).ConfigureAwait(false);
                    await RunWithFallbackAsync(job with { Pass = 2, PassLogName = log }, seconds, p => progress?.Report(0.5 + p / 2), ct).ConfigureAwait(false);
                }
                finally
                {
                    try { Directory.Delete(logDir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
            else
            {
                await RunWithFallbackAsync(job, seconds, p => progress?.Report(p), ct).ConfigureAwait(false);
            }

            if (!File.Exists(temp) || new FileInfo(temp).Length == 0) throw new ConversionException("FFmpeg produced no output.");
            File.Move(temp, output, overwrite: true);
            progress?.Report(1);
            return tracks.Notes.Count > 0 ? string.Join(" ", tracks.Notes) : null;
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            try { if (burnFile is not null && File.Exists(burnFile)) File.Delete(burnFile); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private async Task RunWithFallbackAsync(VideoJob job, double seconds, Action<double> progress, CancellationToken ct)
    {
        var result = await FfmpegRunner.RunAsync(ffmpegPath, VideoCommandBuilder.Build(job), seconds, progress, ct, workingDirectory: PassDirectory(job)).ConfigureAwait(false);
        if (result.ExitCode != 0 && job.HardwareDecode)
        {
            job = job with { HardwareDecode = false };
            result = await FfmpegRunner.RunAsync(ffmpegPath, VideoCommandBuilder.Build(job), seconds, progress, ct, workingDirectory: PassDirectory(job)).ConfigureAwait(false);
        }
        if (result.ExitCode != 0)
            throw new ConversionException(Explain(result.Errors, job));
    }

    private static string? PassDirectory(VideoJob job) => job.PassLogName is { } log ? Path.GetDirectoryName(log) : null;

    private static string Explain(string errors, VideoJob job)
    {
        var cleaned = FfmpegErrors.Clean(errors);
        if (job.Encoder is { IsHardware: true } e &&
            (errors.Contains("No capable devices", StringComparison.OrdinalIgnoreCase) ||
             errors.Contains("OpenEncodeSessionEx failed", StringComparison.OrdinalIgnoreCase) ||
             errors.Contains("Error while opening encoder", StringComparison.OrdinalIgnoreCase) ||
             errors.Contains("Could not open encoder", StringComparison.OrdinalIgnoreCase)))
            return $"The {e.Name} encoder couldn't encode this video. Try the CPU encoder or a different codec." +
                   (cleaned.Length > 0 ? $"{Environment.NewLine}FFmpeg: {cleaned}" : "");
        return cleaned;
    }

    public async Task<CropRect> DetectCropAsync(string input, MediaInfo info, CancellationToken ct = default)
    {
        var v = info.Video!;
        var duration = info.Duration?.TotalSeconds ?? 0;
        var points = duration > 20 ? new[] { 0.1, 0.25, 0.4, 0.55, 0.7, 0.85 } : [0.0];
        int? minX = null, minY = null, maxR = null, maxB = null;
        foreach (var point in points)
        {
            var args = new List<string> { "-hide_banner", "-nostdin", "-loglevel", "info" };
            if (point > 0) args.AddRange(["-ss", (duration * point).ToString("0.###", CultureInfo.InvariantCulture)]);
            args.AddRange(["-i", input, "-map", $"0:{v.Index}", "-frames:v", "24", "-vf", "cropdetect=limit=24:round=2:reset=0", "-f", "null", "-"]);
            var result = await FfmpegRunner.RunAsync(ffmpegPath, args, 0, null, ct, captureStderrLines: true).ConfigureAwait(false);
            var last = result.Output.LastOrDefault(l => l.Contains("crop=", StringComparison.Ordinal));
            if (last is null || CropPattern().Match(last) is not { Success: true } m) continue;
            int Get(int i) => int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture);
            var (w, h, x, y) = (Get(1), Get(2), Get(3), Get(4));
            if (w <= 0 || h <= 0) continue;
            minX = Math.Min(minX ?? x, x);
            minY = Math.Min(minY ?? y, y);
            maxR = Math.Max(maxR ?? x + w, x + w);
            maxB = Math.Max(maxB ?? y + h, y + h);
        }
        if (minX is null) return CropRect.Zero;
        var rotated = v.Rotation is 90 or 270;
        var rawW = rotated ? v.Height : v.Width;
        var rawH = rotated ? v.Width : v.Height;
        var crop = new CropRect(minY!.Value, Math.Max(0, rawH - maxB!.Value), minX.Value, Math.Max(0, rawW - maxR!.Value));
        bool Small(int px, int size) => px < Math.Max(4, size / 100);
        return crop with
        {
            Top = Small(crop.Top, rawH) ? 0 : crop.Top,
            Bottom = Small(crop.Bottom, rawH) ? 0 : crop.Bottom,
            Left = Small(crop.Left, rawW) ? 0 : crop.Left,
            Right = Small(crop.Right, rawW) ? 0 : crop.Right,
        };
    }

    public async Task RenderPreviewAsync(
        string input, MediaInfo info, VideoOptions options, VideoEncoder? encoder, double atSeconds, string pngPath, CancellationToken ct = default)
    {
        var v = info.Video ?? throw new ConversionException("This file has no video track.");
        var crop = options.Crop switch
        {
            CropMode.Custom => options.CustomCrop,
            CropMode.Auto => await DetectCropAsync(input, info, ct).ConfigureAwait(false),
            _ => CropRect.Zero,
        };
        var externals = options.IncludeSubtitleFiles ? VideoCommandBuilder.FindSubtitleFiles(input) : [];
        var job = new VideoJob
        {
            Input = input, Output = pngPath, Info = info, Options = options with { Start = null, End = null }, Encoder = encoder,
            Crop = crop, ExternalSubtitles = externals,
        };
        var tracks = VideoCommandBuilder.PlanTracks(info, job.Options, externals);
        var chain = options.Codec == VideoCodec.Copy || encoder is null ? "" : VideoCommandBuilder.FilterChain(job, tracks, true, out _);

        var at = atSeconds.ToString("0.###", CultureInfo.InvariantCulture);
        var args = new List<string> { "-hide_banner", "-nostdin", "-y", "-loglevel", "error" };
        if (chain.Length > 0) args.AddRange(VideoCommandBuilder.RtxVsrDeviceArgs(job));
        args.AddRange(["-copyts", "-ss", at, "-i", input]);
        foreach (var ext in externals) args.AddRange(["-ss", at, "-i", ext.Path]);
        if (chain.Length > 0) args.AddRange(["-filter_complex", chain, "-map", "[vout]"]);
        else args.AddRange(["-map", $"0:{v.Index}", "-vf", "format=rgb24"]);
        args.AddRange(["-frames:v", "1", "-update", "1", "-c:v", "png", "-f", "image2", pngPath]);
        var result = await FfmpegRunner.RunAsync(ffmpegPath, args, 0, null, ct, priority: System.Diagnostics.ProcessPriorityClass.Normal).ConfigureAwait(false);
        if (result.ExitCode != 0 || !File.Exists(pngPath)) throw new ConversionException(FfmpegErrors.Clean(result.Errors, result.ExitCode));
    }

    [GeneratedRegex(@"crop=(\d+):(\d+):(\d+):(\d+)")]
    private static partial Regex CropPattern();
}
