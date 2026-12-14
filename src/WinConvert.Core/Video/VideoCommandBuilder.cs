using System.Globalization;
using System.Text;

namespace WinConvert.Core.Video;

public sealed record ExternalSubtitle(string Path, string? Language);

public sealed record AudioPlan(AudioTrackInfo Track, string Codec, int Channels, int BitrateKbps, bool Normalize)
{
    public bool IsCopy => Codec == "copy";
}

public sealed record SubtitlePlan(
    int InputIndex, int StreamIndex, int Ordinal, string? Codec, bool IsText, string? Language, bool IsForced,
    string? ExternalPath, string OutputCodec);

public sealed record TrackPlan(IReadOnlyList<AudioPlan> Audio, IReadOnlyList<SubtitlePlan> Subtitles, SubtitlePlan? Burn, IReadOnlyList<string> Notes);

public sealed record VideoJob
{
    public required string Input { get; init; }
    public required string Output { get; init; }
    public required MediaInfo Info { get; init; }
    public required VideoOptions Options { get; init; }
    public VideoEncoder? Encoder { get; init; }
    public CropRect Crop { get; init; } = CropRect.Zero;
    public IReadOnlyList<ExternalSubtitle> ExternalSubtitles { get; init; } = [];
    public bool HardwareDecode { get; init; }
    public int Pass { get; init; }
    public string? PassLogName { get; init; }
    public string? BurnSubtitleFile { get; init; }
}

public sealed record Geometry(CropRect Crop, int ScaleWidth, int ScaleHeight, bool Scale, int OutputWidth, int OutputHeight);

public static class VideoCommandBuilder
{
    private static readonly string[] SubtitleFileExtensions = [".srt", ".ass", ".ssa", ".vtt"];

    public static IReadOnlyList<ExternalSubtitle> FindSubtitleFiles(string input)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(input))!;
        var stem = Path.GetFileNameWithoutExtension(input);
        var found = new List<ExternalSubtitle>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir, stem + ".*").Order(StringComparer.OrdinalIgnoreCase))
            {
                var ext = Path.GetExtension(file);
                if (!SubtitleFileExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase)) continue;
                var middle = Path.GetFileNameWithoutExtension(file)[stem.Length..].Trim('.');
                var language = middle.Split('.').FirstOrDefault(p => p.Length is 2 or 3 && p.All(char.IsAsciiLetter))?.ToLowerInvariant();
                found.Add(new ExternalSubtitle(file, language));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return found;
    }

    public static bool LanguageMatches(string? language, string wanted)
    {
        if (string.IsNullOrWhiteSpace(language)) return false;
        foreach (var w in wanted.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            var x = w.Trim().ToLowerInvariant();
            var l = language.ToLowerInvariant();
            if (l == x || l.StartsWith(x, StringComparison.Ordinal) || x.StartsWith(l, StringComparison.Ordinal) || LanguageAliases(x).Contains(l))
                return true;
        }
        return false;
    }

    private static string[] LanguageAliases(string code) => code switch
    {
        "en" or "eng" or "english" => ["en", "eng"],
        "de" or "ger" or "deu" or "german" => ["de", "ger", "deu"],
        "fr" or "fre" or "fra" or "french" => ["fr", "fre", "fra"],
        "es" or "spa" or "spanish" => ["es", "spa"],
        "it" or "ita" or "italian" => ["it", "ita"],
        "ja" or "jpn" or "japanese" => ["ja", "jpn"],
        "zh" or "chi" or "zho" or "chinese" => ["zh", "chi", "zho"],
        "ko" or "kor" or "korean" => ["ko", "kor"],
        "pt" or "por" or "portuguese" => ["pt", "por"],
        "ru" or "rus" or "russian" => ["ru", "rus"],
        "nl" or "dut" or "nld" or "dutch" => ["nl", "dut", "nld"],
        _ => [code],
    };

    public static TrackPlan PlanTracks(MediaInfo info, VideoOptions o, IReadOnlyList<ExternalSubtitle> externals)
    {
        var notes = new List<string>();
        var audio = new List<AudioPlan>();
        var tracks = Select(info.AudioTracks, o.AudioTracks, o.AudioLanguages, t => t.Language);
        foreach (var t in tracks)
            audio.Add(PlanAudio(t, o));

        var subs = new List<SubtitlePlan>();
        var all = info.SubtitleTracks
            .Select(s => new SubtitlePlan(0, s.Index, s.Ordinal, s.Codec, s.IsText, s.Language, s.IsForced, null, ""))
            .ToList();
        if (o.IncludeSubtitleFiles)
            for (var i = 0; i < externals.Count; i++)
            {
                var ext = Path.GetExtension(externals[i].Path).TrimStart('.').ToLowerInvariant();
                var codec = ext switch { "srt" => "subrip", "vtt" => "webvtt", _ => "ass" };
                all.Add(new SubtitlePlan(i + 1, 0, 0, codec, true, externals[i].Language, false, externals[i].Path, ""));
            }

        SubtitlePlan? burn = o.BurnIn switch
        {
            BurnIn.Forced => all.FirstOrDefault(s => s.IsForced && (o.Subtitles != TrackSelection.Languages || LanguageMatches(s.Language, o.SubtitleLanguages))),
            BurnIn.First => Select(all, o.Subtitles == TrackSelection.None ? TrackSelection.First : o.Subtitles, o.SubtitleLanguages, s => s.Language).FirstOrDefault(),
            _ => null,
        };

        foreach (var s in Select(all, o.Subtitles, o.SubtitleLanguages, s => s.Language))
        {
            if (burn is not null && s == burn) continue;
            var outCodec = SubtitleCodec(s, o.Container);
            if (outCodec is null)
            {
                notes.Add($"Skipped a picture-based subtitle ({MediaInfo.CodecDisplayName(s.Codec ?? "?")}) that {o.Container.Name} can't hold; burn it in or use MKV.");
                continue;
            }
            subs.Add(s with { OutputCodec = outCodec });
        }
        return new TrackPlan(audio, subs, burn, notes);
    }

    private static List<T> Select<T>(IReadOnlyList<T> items, TrackSelection selection, string languages, Func<T, string?> language) =>
        selection switch
        {
            TrackSelection.None => [],
            TrackSelection.First => items.Take(1).ToList(),
            TrackSelection.Languages when !string.IsNullOrWhiteSpace(languages) =>
                items.Where(i => LanguageMatches(language(i), languages)).ToList() is { Count: > 0 } matched ? matched : items.Take(1).ToList(),
            _ => items.ToList(),
        };

    private static string? SubtitleCodec(SubtitlePlan s, VideoContainer c)
    {
        if (c.Id == "mkv") return s.ExternalPath is null ? "copy" : (s.Codec == "webvtt" ? "webvtt" : s.Codec == "subrip" ? "srt" : "ass");
        if (!s.IsText) return null;
        return c.TextSubtitleCodec;
    }

    private static AudioPlan PlanAudio(AudioTrackInfo t, VideoOptions o)
    {
        var c = o.Container;
        var canCopy = t.Codec is not null && (c.AudioPassthrough.Contains("*") || c.AudioPassthrough.Contains(t.Codec));
        var changes = o.Mixdown != Mixdown.Keep || o.NormalizeAudio;
        var choice = o.AudioCodec;
        if (choice == AudioCodecChoice.Copy && (!canCopy || changes)) choice = AudioCodecChoice.Auto;
        if (choice == AudioCodecChoice.Auto)
        {
            if (canCopy && !changes) return new AudioPlan(t, "copy", 0, 0, false);
            choice = c.Id == "webm" ? AudioCodecChoice.Opus : AudioCodecChoice.Aac;
        }
        if (choice == AudioCodecChoice.Copy) return new AudioPlan(t, "copy", 0, 0, false);
        if (!c.AudioCodecs.Contains(choice)) choice = c.Id == "webm" ? AudioCodecChoice.Opus : AudioCodecChoice.Aac;

        var encoder = choice switch
        {
            AudioCodecChoice.Opus => "libopus",
            AudioCodecChoice.Ac3 => "ac3",
            AudioCodecChoice.Eac3 => "eac3",
            AudioCodecChoice.Flac => "flac",
            AudioCodecChoice.Mp3 => "libmp3lame",
            _ => "aac",
        };
        var source = Math.Max(1, t.Channels);
        var channels = o.Mixdown switch
        {
            Mixdown.Mono => 1,
            Mixdown.Stereo => 2,
            Mixdown.Surround51 => Math.Min(6, source),
            _ => 0,
        };
        var outChannels = channels > 0 ? channels : source;
        var max = encoder switch { "libmp3lame" => 2, "ac3" or "eac3" => 6, _ => 8 };
        if (outChannels > max)
        {
            channels = max;
            outChannels = max;
        }
        var bitrate = o.AudioBitrateKbps > 0 ? o.AudioBitrateKbps : DefaultAudioBitrate(encoder, outChannels);
        return new AudioPlan(t, encoder, channels, bitrate, o.NormalizeAudio);
    }

    private static int DefaultAudioBitrate(string encoder, int channels) => encoder switch
    {
        "flac" => 0,
        "libopus" => channels switch { 1 => 64, 2 => 128, <= 6 => 256, _ => 384 },
        "ac3" => channels <= 2 ? 192 : 448,
        "eac3" => channels <= 2 ? 160 : 384,
        "libmp3lame" => channels == 1 ? 96 : 192,
        _ => channels switch { 1 => 96, 2 => 160, <= 6 => 384, _ => 512 },
    };

    public static int TargetBitrateKbps(VideoOptions o, MediaInfo info, TrackPlan tracks)
    {
        var seconds = Math.Max(1, ClipSeconds(info, o));
        var audioKbps = tracks.Audio.Sum(a => a.IsCopy ? (int)((a.Track.BitRate ?? 192_000) / 1000) : a.BitrateKbps == 0 ? 900 : a.BitrateKbps);
        var totalKbps = o.TargetSizeMb * 8 * 1024 * 1024 / 1000 / seconds * 0.97;
        return Math.Max(100, (int)(totalKbps - audioKbps));
    }

    public static double ClipSeconds(MediaInfo info, VideoOptions o)
    {
        var total = info.Duration?.TotalSeconds ?? 0;
        var start = o.Start?.TotalSeconds ?? 0;
        var end = o.End?.TotalSeconds is double e && e > start ? Math.Min(e, total > 0 ? total : e) : total;
        return Math.Max(0, end - start);
    }

    public static Geometry ComputeGeometry(VideoStreamInfo v, VideoOptions o, CropRect crop)
    {
        var rotated = v.Rotation is 90 or 270;
        var rawW = rotated ? v.Height : v.Width;
        var rawH = rotated ? v.Width : v.Height;
        var sar = rotated ? 1 : v.SampleAspectRatio;

        var c = crop with
        {
            Top = Math.Clamp(crop.Top, 0, rawH / 2 - 8),
            Bottom = Math.Clamp(crop.Bottom, 0, rawH / 2 - 8),
            Left = Math.Clamp(crop.Left, 0, rawW / 2 - 8),
            Right = Math.Clamp(crop.Right, 0, rawW / 2 - 8),
        };
        c = c with { Top = c.Top & ~1, Bottom = c.Bottom & ~1, Left = c.Left & ~1, Right = c.Right & ~1 };
        var cw = rawW - c.Left - c.Right;
        var ch = rawH - c.Top - c.Bottom;

        double dw = cw * sar, dh = ch;
        var swap = o.Transform is Transform.Rotate90 or Transform.Rotate270;
        if (swap) (dw, dh) = (dh, dw);

        var factor = 1.0;
        if (o.MaxHeight > 0)
        {
            var (bw, bh) = VideoCatalog.ResolutionBox(o.MaxHeight);
            if (dh > dw) (bw, bh) = (bh, bw);
            factor = Math.Min(bw / dw, bh / dh);
            if (!o.AllowUpscale) factor = Math.Min(factor, 1);
        }
        var outW = Even(dw * factor);
        var outH = Even(dh * factor);
        var (sw, sh) = swap ? (outH, outW) : (outW, outH);
        var scale = sw != cw || sh != ch || Math.Abs(sar - 1) > 0.001;
        return new Geometry(c, sw, sh, scale, outW, outH);
    }

    private static int Even(double v) => Math.Max(2, (int)Math.Round(v / 2) * 2);

    public static (string PixelFormat, bool TenBit, bool ToneMap) PixelPlan(VideoJob job)
    {
        var v = job.Info.Video!;
        var e = job.Encoder;
        var o = job.Options;
        if (e is null) return ("", false, false);
        if (e.FfmpegName == "prores_ks") return ("yuv422p10le", true, v.IsHdr && o.Hdr == HdrMode.ToneMapToSdr);
        if (e.FfmpegName == "ffv1") return ("", v.BitDepth > 8, false);

        var tenBit = o.Depth switch
        {
            ColorDepth.Ten => e.TenBit,
            ColorDepth.Eight => false,
            _ => v.BitDepth > 8 && e.TenBit && e.Codec != VideoCodec.H264,
        };
        var toneMap = v.IsHdr && (!tenBit || o.Hdr == HdrMode.ToneMapToSdr || e.Codec == VideoCodec.H264);
        if (toneMap && o.Depth != ColorDepth.Ten) tenBit = false;

        var hw = e.IsHardware;
        var pix = tenBit
            ? (hw ? "p010le" : "yuv420p10le")
            : (e.Vendor is EncoderVendor.Amd or EncoderVendor.Intel ? "nv12" : "yuv420p");
        return (pix, tenBit, toneMap);
    }

    public static string FilterChain(VideoJob job, TrackPlan tracks, bool forPreview, out string? burnBitmapInput)
    {
        var v = job.Info.Video!;
        var o = job.Options;
        burnBitmapInput = null;
        var pre = new List<string>();
        var post = new List<string>();

        if (o.Deinterlace == DeinterlaceMode.Always) pre.Add("bwdif=mode=send_frame:deint=all");
        else if (o.Deinterlace == DeinterlaceMode.Auto && v.Interlaced) pre.Add("bwdif=mode=send_frame:deint=all");
        if (o.Deblock) pre.Add("deblock");
        var denoise = o.Denoise switch
        {
            FilterStrength.Light => "hqdn3d=2:1:2:3",
            FilterStrength.Medium => "hqdn3d=3:2:2:3",
            FilterStrength.Strong => "hqdn3d=7:7:5:5",
            _ => null,
        };
        if (denoise is not null) pre.Add(denoise);

        if (tracks.Burn is { } burn)
        {
            if (burn.IsText)
            {
                var file = job.BurnSubtitleFile ?? burn.ExternalPath ?? job.Input;
                var si = job.BurnSubtitleFile is null && burn.ExternalPath is null ? $":si={burn.Ordinal}" : "";
                pre.Add($"subtitles=filename={EscapeFilterValue(file.Replace('\\', '/'))}{si}");
            }
            else
            {
                burnBitmapInput = $"{burn.InputIndex}:{burn.StreamIndex}";
            }
        }

        var g = ComputeGeometry(v, o, job.Crop);
        if (!g.Crop.IsZero)
        {
            var rotated = v.Rotation is 90 or 270;
            var rawW = rotated ? v.Height : v.Width;
            var rawH = rotated ? v.Width : v.Height;
            post.Add($"crop={rawW - g.Crop.Left - g.Crop.Right}:{rawH - g.Crop.Top - g.Crop.Bottom}:{g.Crop.Left}:{g.Crop.Top}");
        }
        if (g.Scale && UsesRtxVsr(job))
        {
            var bits = PixelPlan(job).TenBit || v.BitDepth > 8 ? 10 : 8;
            post.Add($"format={(bits > 8 ? "p010" : "nv12")},hwupload,{RtxVsr.Filter(g.ScaleWidth, g.ScaleHeight, bits)},hwdownload,format={(bits > 8 ? "p010" : "nv12")},setsar=1");
        }
        else if (g.Scale) post.Add($"scale={g.ScaleWidth}:{g.ScaleHeight}:flags=lanczos,setsar=1");
        post.AddRange(o.Transform switch
        {
            Transform.Rotate90 => ["transpose=clock"],
            Transform.Rotate180 => ["hflip", "vflip"],
            Transform.Rotate270 => ["transpose=cclock"],
            Transform.FlipHorizontal => ["hflip"],
            Transform.FlipVertical => ["vflip"],
            _ => [],
        });
        var sharpen = o.Sharpen switch
        {
            FilterStrength.Light => "unsharp=5:5:0.5:5:5:0",
            FilterStrength.Medium => "unsharp=5:5:1.0:5:5:0",
            FilterStrength.Strong => "unsharp=5:5:1.5:5:5:0",
            _ => null,
        };
        if (sharpen is not null) post.Add(sharpen);
        if (o.Grayscale) post.Add("hue=s=0");

        var (pix, _, toneMap) = PixelPlan(job);
        if (toneMap)
            post.Add("zscale=t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=hable:desat=0,zscale=t=bt709:m=bt709:r=tv");
        if (forPreview) post.Add("format=rgb24");
        else if (pix.Length > 0) post.Add($"format={pix}");

        var vin = $"[0:{v.Index}]";
        if (burnBitmapInput is not null)
        {
            var first = pre.Count > 0 ? $"{vin}{string.Join(',', pre)}[pre];[pre]" : vin;
            return $"{first}[{burnBitmapInput}]overlay=eof_action=pass:repeatlast=0[ov];[ov]{(post.Count > 0 ? string.Join(',', post) : "null")}[vout]";
        }
        var all = pre.Concat(post).ToList();
        return all.Count == 0 ? "" : $"{vin}{string.Join(',', all)}[vout]";
    }

    public static bool UsesRtxVsr(VideoJob job)
    {
        if (job.Options.Upscaler != Upscaler.RtxVsr || job.Info.Video is not { } v) return false;
        var g = ComputeGeometry(v, job.Options, job.Crop);
        var rotated = v.Rotation is 90 or 270;
        var cropW = (rotated ? v.Height : v.Width) - g.Crop.Left - g.Crop.Right;
        var cropH = (rotated ? v.Width : v.Height) - g.Crop.Top - g.Crop.Bottom;
        return g.Scale && g.ScaleWidth >= cropW && g.ScaleHeight > cropH;
    }

    public static IEnumerable<string> RtxVsrDeviceArgs(VideoJob job) =>
        UsesRtxVsr(job) ? ["-init_hw_device", "d3d11va=vsr", "-filter_hw_device", "vsr"] : [];

    public static string EscapeFilterValue(string value)
    {
        var level1 = new StringBuilder();
        foreach (var ch in value)
        {
            if (ch is '\\' or '\'' or ':') level1.Append('\\');
            level1.Append(ch);
        }
        var level2 = new StringBuilder();
        foreach (var ch in level1.ToString())
        {
            if (ch is '\\' or '\'' or '[' or ']' or ',' or ';') level2.Append('\\');
            level2.Append(ch);
        }
        return level2.ToString();
    }

    public static List<string> Build(VideoJob job)
    {
        var info = job.Info;
        var o = job.Options;
        var v = info.Video ?? throw new InvalidDataException("The file has no video track.");
        var tracks = PlanTracks(info, o, job.ExternalSubtitles);
        var copy = o.Codec == VideoCodec.Copy || job.Encoder is null;
        var e = job.Encoder;

        var args = new List<string> { "-hide_banner", "-nostdin", "-y", "-loglevel", "error", "-progress", "pipe:1", "-nostats" };
        if (job.HardwareDecode && !copy) args.AddRange(["-hwaccel", "auto"]);
        if (!copy) args.AddRange(RtxVsrDeviceArgs(job));
        if (o.Start is { } startAt) args.AddRange(["-ss", Seconds(startAt)]);
        if (o.End is { } en) args.AddRange(["-to", Seconds(en)]);
        args.AddRange(["-i", job.Input]);
        if (job.Pass != 1)
            foreach (var ext in job.ExternalSubtitles)
            {
                if (o.Start is { } s2) args.AddRange(["-ss", Seconds(s2)]);
                args.AddRange(["-i", ext.Path]);
            }

        string? chain = null;
        if (!copy)
        {
            chain = FilterChain(job, tracks, false, out _);
            if (chain.Length > 0) args.AddRange(["-filter_complex", chain]);
        }
        args.AddRange(["-map", chain is { Length: > 0 } ? "[vout]" : $"0:{v.Index}"]);

        if (job.Pass != 1)
        {
            foreach (var a in tracks.Audio) args.AddRange(["-map", $"0:{a.Track.Index}"]);
            foreach (var s in tracks.Subtitles) args.AddRange(["-map", $"{s.InputIndex}:{s.StreamIndex}"]);
            args.AddRange(["-map_metadata", o.KeepMetadata ? "0" : "-1"]);
            args.AddRange(["-map_chapters", o.KeepChapters && o.Container.Chapters ? "0" : "-1"]);
        }

        if (copy)
        {
            args.AddRange(["-c:v", "copy"]);
        }
        else
        {
            args.AddRange(["-c:v", e!.FfmpegName]);
            args.AddRange(EncoderArgs(job, tracks));
        }
        if ((copy ? v.Codec == "hevc" : e!.Codec == VideoCodec.Hevc) && o.Container.Id is "mp4" or "mov")
            args.AddRange(["-tag:v", "hvc1"]);

        if (job.Pass == 1)
        {
            args.AddRange(["-an", "-sn", "-dn", "-f", "null", "NUL"]);
            return args;
        }

        for (var i = 0; i < tracks.Audio.Count; i++)
        {
            var a = tracks.Audio[i];
            var n = i.ToString(CultureInfo.InvariantCulture);
            args.AddRange([$"-c:a:{n}", a.Codec]);
            if (a.IsCopy) continue;
            if (a.BitrateKbps > 0) args.AddRange([$"-b:a:{n}", $"{a.BitrateKbps}k"]);
            if (a.Channels > 0) args.AddRange([$"-ac:a:{n}", a.Channels.ToString(CultureInfo.InvariantCulture)]);
            var filters = new List<string>();
            if (a.Normalize) filters.Add("loudnorm=I=-16:TP=-1.5:LRA=11");
            if (a.Codec == "libopus") filters.Add("aformat=channel_layouts=7.1|5.1|stereo|mono");
            if (filters.Count > 0) args.AddRange([$"-filter:a:{n}", string.Join(',', filters)]);
        }
        for (var i = 0; i < tracks.Subtitles.Count; i++)
        {
            var s = tracks.Subtitles[i];
            var n = i.ToString(CultureInfo.InvariantCulture);
            args.AddRange([$"-c:s:{n}", s.OutputCodec]);
            if (s.ExternalPath is not null && s.Language is not null) args.AddRange([$"-metadata:s:s:{n}", $"language={s.Language}"]);
        }

        if (o.Container.Id is "mp4" or "mov" && o.WebOptimized) args.AddRange(["-movflags", "+faststart"]);
        args.AddRange(["-max_muxing_queue_size", "4096", "-f", o.Container.Muxer, job.Output]);
        return args;
    }

    private static IEnumerable<string> EncoderArgs(VideoJob job, TrackPlan tracks)
    {
        var e = job.Encoder!;
        var o = job.Options;
        var v = job.Info.Video!;
        var args = new List<string>();
        var (pix, tenBit, toneMap) = PixelPlan(job);

        if (e.FfmpegName == "prores_ks")
        {
            args.AddRange(["-profile:v", "3", "-vendor", "apl0"]);
        }
        else if (e.FfmpegName == "ffv1")
        {
            args.AddRange(["-level", "3", "-g", "1", "-slices", "16", "-slicecrc", "1"]);
        }
        else
        {
            var bitrate = o.RateControl switch
            {
                RateControl.AverageBitrate => o.BitrateKbps,
                RateControl.TargetSize => TargetBitrateKbps(o, job.Info, tracks),
                _ => 0,
            };
            args.AddRange(bitrate > 0 ? BitrateArgs(e, bitrate) : VideoCatalog.QualityArgs(e, o.Quality, e.Codec));
            args.AddRange(VideoCatalog.SpeedArgs(e, o.Speed));

            var x265 = new List<string>();
            if (e.FfmpegName == "libx264") args.AddRange(["-profile:v", tenBit ? "high10" : "high"]);
            if (e.FfmpegName is "libx265" or "hevc_nvenc" or "hevc_amf" or "hevc_qsv" && tenBit) args.AddRange(["-profile:v", "main10"]);
            if (e.FfmpegName == "libvpx-vp9" && tenBit) args.AddRange(["-profile:v", "2"]);
            if (e.FfmpegName == "libx265")
            {
                if (tenBit && v.IsHdr && !toneMap) x265.Add("hdr10-opt=1");
                x265.Add("log-level=error");
            }

            if (job.Pass > 0 && bitrate > 0 && VideoCatalog.SupportsTwoPass(e))
            {
                var log = Path.GetFileName(job.PassLogName ?? "winconvert-pass");
                if (e.FfmpegName == "libx265") x265.AddRange([$"pass={job.Pass}", $"stats={log}.log"]);
                else args.AddRange(["-pass", job.Pass.ToString(CultureInfo.InvariantCulture), "-passlogfile", log]);
            }
            if (x265.Count > 0) args.AddRange(["-x265-params", string.Join(':', x265)]);
        }

        if (pix.Length > 0) args.AddRange(["-pix_fmt", pix]);
        if (toneMap)
            args.AddRange(["-color_primaries", "bt709", "-color_trc", "bt709", "-colorspace", "bt709"]);
        else if (v.IsHdr && tenBit)
        {
            if (v.ColorPrimaries is { } cp) args.AddRange(["-color_primaries", cp]);
            if (v.ColorTransfer is { } ct) args.AddRange(["-color_trc", ct]);
            if (v.ColorSpace is { } cs) args.AddRange(["-colorspace", cs]);
        }

        if (o.FrameRateMode == FrameRateMode.Constant)
            args.AddRange(["-r", Rate(o.FrameRate), "-fps_mode", "cfr"]);
        else if (o.FrameRateMode == FrameRateMode.Peak && v.FrameRate > o.FrameRate + 0.01)
            args.AddRange(["-r", Rate(o.FrameRate)]);
        return args;
    }

    private static IEnumerable<string> BitrateArgs(VideoEncoder e, int kbps)
    {
        string K(double x) => $"{(int)Math.Round(x)}k";
        return e.FfmpegName switch
        {
            "h264_nvenc" or "hevc_nvenc" or "av1_nvenc" => ["-rc", "vbr", "-b:v", K(kbps), "-maxrate", K(kbps * 1.5), "-bufsize", K(kbps * 2)],
            "h264_amf" or "hevc_amf" or "av1_amf" => ["-rc", "vbr_peak", "-b:v", K(kbps), "-maxrate", K(kbps * 1.5)],
            "h264_qsv" or "hevc_qsv" or "av1_qsv" or "vp9_qsv" => ["-b:v", K(kbps), "-maxrate", K(kbps * 1.5)],
            _ => ["-b:v", K(kbps)],
        };
    }

    private static string Rate(double fps) => fps switch
    {
        > 23.97 and < 23.98 => "24000/1001",
        > 29.96 and < 29.98 => "30000/1001",
        > 59.93 and < 59.95 => "60000/1001",
        _ => fps.ToString("0.###", CultureInfo.InvariantCulture),
    };

    public static string Seconds(TimeSpan t) => t.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);
}
