using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace WinConvert.Core;

public sealed record VideoStreamInfo
{
    public int Index { get; init; }
    public string Codec { get; init; } = "";
    public int Width { get; init; }
    public int Height { get; init; }
    public double FrameRate { get; init; }
    public string? PixelFormat { get; init; }
    public int BitDepth { get; init; } = 8;
    public string? ColorTransfer { get; init; }
    public string? ColorPrimaries { get; init; }
    public string? ColorSpace { get; init; }
    public int Rotation { get; init; }
    public bool Interlaced { get; init; }
    public long? BitRate { get; init; }
    public double SampleAspectRatio { get; init; } = 1;

    public int SquareWidth => SampleAspectRatio is > 0 and not 1 ? (int)Math.Round(Width * SampleAspectRatio) : Width;

    public bool IsHdr => ColorTransfer is "smpte2084" or "arib-std-b67";
    public bool IsDolbyVisionOrHlg => ColorTransfer == "arib-std-b67";

    public int DisplayWidth => Rotation is 90 or 270 ? Height : SquareWidth;
    public int DisplayHeight => Rotation is 90 or 270 ? SquareWidth : Height;
}

public sealed record AudioTrackInfo(
    int Index, int Ordinal, string? Codec, int Channels, string? ChannelLayout, int SampleRate,
    string? Language, string? Title, bool IsDefault, long? BitRate)
{
    public string Describe()
    {
        var parts = new List<string>();
        if (Codec is not null) parts.Add(MediaInfo.CodecDisplayName(Codec));
        if (Channels > 0) parts.Add(MediaInfo.ChannelName(Channels));
        if (Language is not null) parts.Add(Language);
        if (!string.IsNullOrWhiteSpace(Title)) parts.Add(Title);
        return string.Join(" · ", parts);
    }
}

public sealed record SubtitleTrackInfo(
    int Index, int Ordinal, string? Codec, string? Language, string? Title, bool IsDefault, bool IsForced)
{
    public static readonly HashSet<string> TextCodecs = new(StringComparer.OrdinalIgnoreCase)
    {
        "subrip", "srt", "ass", "ssa", "mov_text", "webvtt", "text", "microdvd", "subviewer", "subviewer1",
        "sami", "realtext", "pjs", "mpl2", "vplayer", "jacosub", "stl", "eia_608", "ttml",
    };

    public bool IsText => Codec is not null && TextCodecs.Contains(Codec);
}

public sealed record MediaInfo
{
    public string ContainerName { get; init; } = "";
    public TimeSpan? Duration { get; init; }
    public long? BitRate { get; init; }
    public long? AudioBitRate { get; init; }
    public string? Codec { get; init; }
    public string? SampleFormat { get; init; }
    public int SampleRate { get; init; }
    public int Channels { get; init; }
    public int? BitsPerSample { get; init; }
    public int? AudioStreamIndex { get; init; }
    public int? CoverStreamIndex { get; init; }
    public IReadOnlyDictionary<string, string> Tags { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public VideoStreamInfo? Video { get; init; }
    public IReadOnlyList<AudioTrackInfo> AudioTracks { get; init; } = [];
    public IReadOnlyList<SubtitleTrackInfo> SubtitleTracks { get; init; } = [];
    public int ChapterCount { get; init; }

    public bool HasAudio => AudioStreamIndex is not null;
    public bool HasVideo => Video is not null;

    public string VideoSummary
    {
        get
        {
            if (Video is not { } v) return Summary;
            var parts = new List<string> { CodecDisplayName(v.Codec), $"{v.DisplayWidth}×{v.DisplayHeight}" };
            if (v.FrameRate > 0) parts.Add($"{v.FrameRate:0.###} fps");
            if (v.IsHdr) parts.Add(v.ColorTransfer == "arib-std-b67" ? "HLG" : "HDR");
            else if (v.BitDepth > 8) parts.Add($"{v.BitDepth}-bit");
            if (v.Interlaced) parts.Add("interlaced");
            if (Duration is { } d) parts.Add(d.TotalHours >= 1 ? d.ToString(@"h\:mm\:ss") : d.ToString(@"m\:ss"));
            if (AudioTracks.Count > 0) parts.Add(AudioTracks.Count == 1 ? "1 audio track" : $"{AudioTracks.Count} audio tracks");
            if (SubtitleTracks.Count > 0) parts.Add(SubtitleTracks.Count == 1 ? "1 subtitle" : $"{SubtitleTracks.Count} subtitles");
            return string.Join(" · ", parts);
        }
    }

    public static string ChannelName(int channels) => channels switch
    {
        1 => "mono", 2 => "stereo", 6 => "5.1", 8 => "7.1", _ => $"{channels} ch",
    };

    public string Summary
    {
        get
        {
            if (!HasAudio) return "No audio stream";
            var parts = new List<string>();
            if (Codec is not null) parts.Add(CodecDisplayName(Codec));
            if (SampleRate > 0) parts.Add($"{SampleRate / 1000.0:0.#} kHz");
            if (BitsPerSample is > 0) parts.Add($"{BitsPerSample}-bit");
            if (Channels > 0) parts.Add(ChannelName(Channels));
            if (Duration is { } d) parts.Add(d.TotalHours >= 1 ? d.ToString(@"h\:mm\:ss") : d.ToString(@"m\:ss"));
            return string.Join(" · ", parts);
        }
    }

    public static string CodecDisplayName(string codec) => codec switch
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
        "h264" => "H.264",
        "hevc" => "H.265",
        "av1" => "AV1",
        "vp9" => "VP9",
        "vp8" => "VP8",
        "mpeg2video" => "MPEG-2",
        "mpeg4" => "MPEG-4",
        "prores" => "ProRes",
        "ffv1" => "FFV1",
        "msmpeg4v3" => "DivX",
        "wmv3" => "WMV",
        "vc1" => "VC-1",
        "mjpeg" => "Motion JPEG",
        _ when codec.StartsWith("pcm_", StringComparison.Ordinal) => "PCM",
        _ when codec.StartsWith("dsd_", StringComparison.Ordinal) => "DSD",
        _ => codec.ToUpperInvariant(),
    };
}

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
        foreach (var a in new[] { "-v", "error", "-print_format", "json", "-show_format", "-show_streams", "-show_chapters", path })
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
        var tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var audioTracks = new List<AudioTrackInfo>();
        var subtitleTracks = new List<SubtitleTrackInfo>();
        VideoStreamInfo? video = null;

        if (root.TryGetProperty("format", out var fmt))
        {
            info = info with
            {
                ContainerName = Str(fmt, "format_name") ?? "",
                Duration = Dbl(fmt, "duration") is double d && d > 0 ? TimeSpan.FromSeconds(d) : null,
                BitRate = Lng(fmt, "bit_rate"),
            };
            AddTags(fmt, tags);
        }

        if (root.TryGetProperty("streams", out var streams))
        {
            foreach (var s in streams.EnumerateArray())
            {
                var type = Str(s, "codec_type");
                var index = s.TryGetProperty("index", out var ix) ? ix.GetInt32() : -1;
                var isCover = s.TryGetProperty("disposition", out var dispo) && dispo.TryGetProperty("attached_pic", out var apic) && apic.GetInt32() == 1;
                var language = Tag(s, "language") is { } lang && lang != "und" ? lang : null;
                if (type == "audio")
                {
                    audioTracks.Add(new AudioTrackInfo(
                        index, audioTracks.Count, Str(s, "codec_name"), (int)(Lng(s, "channels") ?? 0), Str(s, "channel_layout"),
                        (int)(Lng(s, "sample_rate") ?? 0), language, Tag(s, "title"), Disposition(s, "default"), Lng(s, "bit_rate")));
                }
                else if (type == "subtitle")
                {
                    subtitleTracks.Add(new SubtitleTrackInfo(
                        index, subtitleTracks.Count, Str(s, "codec_name"), language, Tag(s, "title"),
                        Disposition(s, "default"), Disposition(s, "forced")));
                }
                else if (type == "video" && !isCover && video is null)
                {
                    video = ParseVideo(s, index);
                }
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
                        AudioBitRate = Lng(s, "bit_rate"),
                        Duration = info.Duration ?? (Dbl(s, "duration") is double sd && sd > 0 ? TimeSpan.FromSeconds(sd) : null),
                    };
                    AddTags(s, tags);
                }
                else if (type == "video" && info.CoverStreamIndex is null &&
                         s.TryGetProperty("disposition", out var disp) &&
                         disp.TryGetProperty("attached_pic", out var ap) && ap.GetInt32() == 1)
                {
                    info = info with { CoverStreamIndex = index };
                }
            }
        }
        var chapters = root.TryGetProperty("chapters", out var ch) && ch.ValueKind == JsonValueKind.Array ? ch.GetArrayLength() : 0;
        return info with
        {
            Tags = tags, Video = video, AudioTracks = audioTracks, SubtitleTracks = subtitleTracks, ChapterCount = chapters,
        };
    }

    private static VideoStreamInfo ParseVideo(JsonElement s, int index)
    {
        var pix = Str(s, "pix_fmt");
        var bits = (int?)Lng(s, "bits_per_raw_sample") ?? 0;
        if (bits == 0 && pix is not null)
            bits = pix.Contains("12") ? 12 : pix.Contains("10") ? 10 : 8;
        var rotation = 0;
        if (s.TryGetProperty("side_data_list", out var sd) && sd.ValueKind == JsonValueKind.Array)
            foreach (var d in sd.EnumerateArray())
                if (d.TryGetProperty("rotation", out var r) && r.ValueKind == JsonValueKind.Number)
                    rotation = (int)Math.Round(r.GetDouble());
        if (rotation == 0 && Tag(s, "rotate") is { } rot && int.TryParse(rot, out var rv)) rotation = -rv;
        rotation = ((rotation % 360) + 360) % 360;
        var fieldOrder = Str(s, "field_order");
        return new VideoStreamInfo
        {
            Index = index,
            Codec = Str(s, "codec_name") ?? "",
            Width = (int)(Lng(s, "width") ?? 0),
            Height = (int)(Lng(s, "height") ?? 0),
            FrameRate = Rate(Str(s, "avg_frame_rate")) is > 0 and < 1000 and var avg ? avg : Rate(Str(s, "r_frame_rate")),
            PixelFormat = pix,
            BitDepth = bits > 0 ? bits : 8,
            ColorTransfer = Str(s, "color_transfer"),
            ColorPrimaries = Str(s, "color_primaries"),
            ColorSpace = Str(s, "color_space"),
            Rotation = rotation,
            Interlaced = fieldOrder is not null and not "progressive" and not "unknown",
            BitRate = Lng(s, "bit_rate"),
            SampleAspectRatio = Str(s, "sample_aspect_ratio") is { } sar && sar.Replace(':', '/') is var r2 && Rate(r2) is > 0.1 and < 10 and var sv ? sv : 1,
        };
    }

    private static double Rate(string? value)
    {
        if (value is null) return 0;
        var parts = value.Split('/');
        if (parts.Length == 2 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0)
            return n / d;
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    private static string? Tag(JsonElement e, string name)
    {
        if (!e.TryGetProperty("tags", out var t) || t.ValueKind != JsonValueKind.Object) return null;
        foreach (var p in t.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
                return p.Value.GetString();
        return null;
    }

    private static bool Disposition(JsonElement e, string name) =>
        e.TryGetProperty("disposition", out var d) && d.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.GetInt32() == 1;

    private static void AddTags(JsonElement e, Dictionary<string, string> tags)
    {
        if (!e.TryGetProperty("tags", out var t) || t.ValueKind != JsonValueKind.Object) return;
        foreach (var p in t.EnumerateObject())
            if (p.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.Value.GetString()))
                tags.TryAdd(p.Name, p.Value.GetString()!.Trim());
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
