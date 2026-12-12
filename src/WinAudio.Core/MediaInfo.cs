using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace WinAudio.Core;

/// <summary>What ffprobe found in a source file.</summary>
public sealed record MediaInfo
{
    public string ContainerName { get; init; } = "";
    public TimeSpan? Duration { get; init; }
    public long? BitRate { get; init; }
    public string? Codec { get; init; }
    public string? SampleFormat { get; init; }
    public int SampleRate { get; init; }
    public int Channels { get; init; }
    public int? BitsPerSample { get; init; }
    /// <summary>Absolute stream index of the first audio stream; null if the file has no audio.</summary>
    public int? AudioStreamIndex { get; init; }
    /// <summary>Absolute stream index of embedded cover art, if any.</summary>
    public int? CoverStreamIndex { get; init; }

    public bool HasAudio => AudioStreamIndex is not null;

    public string Summary
    {
        get
        {
            if (!HasAudio) return "No audio stream";
            var parts = new List<string>();
            if (Codec is not null) parts.Add(CodecDisplayName(Codec));
            if (SampleRate > 0) parts.Add($"{SampleRate / 1000.0:0.#} kHz");
            if (BitsPerSample is > 0) parts.Add($"{BitsPerSample}-bit");
            if (Channels > 0) parts.Add(Channels switch { 1 => "mono", 2 => "stereo", 6 => "5.1", 8 => "7.1", _ => $"{Channels} ch" });
            if (Duration is { } d) parts.Add(d.TotalHours >= 1 ? d.ToString(@"h\:mm\:ss") : d.ToString(@"m\:ss"));
            return string.Join(" · ", parts);
        }
    }

    private static string CodecDisplayName(string codec) => codec switch
    {
        "mp3" or "mp3float" => "MP3",
        "aac" => "AAC",
        "flac" => "FLAC",
        "alac" => "ALAC",
        "opus" => "Opus",
        "vorbis" => "Vorbis",
        "wmav1" or "wmav2" or "wmapro" or "wmavoice" => "WMA",
        "wmalossless" => "WMA Lossless",
        "ac3" => "AC-3",
        "eac3" => "E-AC-3",
        "dts" => "DTS",
        "truehd" => "TrueHD",
        "ape" => "Monkey's Audio",
        "wavpack" => "WavPack",
        _ when codec.StartsWith("pcm_", StringComparison.Ordinal) => "PCM",
        _ when codec.StartsWith("dsd_", StringComparison.Ordinal) => "DSD",
        _ => codec.ToUpperInvariant(),
    };
}

/// <summary>Reads file details with ffprobe.</summary>
public sealed class MediaProber(string ffprobePath)
{
    public async Task<MediaInfo> ProbeAsync(string path, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(ffprobePath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in new[] { "-v", "error", "-print_format", "json", "-show_format", "-show_streams", path })
            psi.ArgumentList.Add(a);

        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Could not start ffprobe.");
        var stdoutTask = p.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = p.StandardError.ReadToEndAsync(ct);
        try
        {
            await p.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { p.Kill(true); } catch { }
            throw;
        }
        var json = await stdoutTask.ConfigureAwait(false);
        var err = await stderrTask.ConfigureAwait(false);
        if (p.ExitCode != 0 || string.IsNullOrWhiteSpace(json))
        {
            // ffprobe prefixes errors with the file path; the user already sees the file name.
            var reason = FfmpegErrors.Clean(err.Replace(path + ": ", "", StringComparison.OrdinalIgnoreCase));
            throw new InvalidDataException(string.IsNullOrWhiteSpace(err) ? "Not a readable media file." : reason);
        }

        return Parse(json);
    }

    public static MediaInfo Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var info = new MediaInfo();

        if (root.TryGetProperty("format", out var fmt))
        {
            info = info with
            {
                ContainerName = Str(fmt, "format_name") ?? "",
                Duration = Dbl(fmt, "duration") is double d && d > 0 ? TimeSpan.FromSeconds(d) : null,
                BitRate = Lng(fmt, "bit_rate"),
            };
        }

        if (root.TryGetProperty("streams", out var streams))
        {
            foreach (var s in streams.EnumerateArray())
            {
                var type = Str(s, "codec_type");
                var index = s.TryGetProperty("index", out var ix) ? ix.GetInt32() : -1;
                if (type == "audio" && info.AudioStreamIndex is null)
                {
                    var bits = (int?)Lng(s, "bits_per_raw_sample") ?? 0;
                    if (bits == 0) bits = (int?)Lng(s, "bits_per_sample") ?? 0;
                    info = info with
                    {
                        AudioStreamIndex = index,
                        Codec = Str(s, "codec_name"),
                        SampleFormat = Str(s, "sample_fmt"),
                        SampleRate = (int)(Lng(s, "sample_rate") ?? 0),
                        Channels = (int)(Lng(s, "channels") ?? 0),
                        BitsPerSample = bits > 0 ? bits : null,
                        Duration = info.Duration ?? (Dbl(s, "duration") is double sd && sd > 0 ? TimeSpan.FromSeconds(sd) : null),
                    };
                }
                else if (type == "video" && info.CoverStreamIndex is null &&
                         s.TryGetProperty("disposition", out var disp) &&
                         disp.TryGetProperty("attached_pic", out var ap) && ap.GetInt32() == 1)
                {
                    info = info with { CoverStreamIndex = index };
                }
            }
        }
        return info;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Dbl(JsonElement e, string name) =>
        Str(e, name) is { } s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

    private static long? Lng(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n)) return n;
        if (v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var m)) return m;
        return null;
    }
}
