using System.Globalization;
using WinConvert.Core.Video;

namespace WinConvert.Cli;

internal static class VideoArgs
{
    public static readonly OptionSpec[] Options =
    [
        new("audio-only", 'a'),
        new("vcodec", null, true),
        new("encoder", 'e', true),
        new("rf", null, true),
        new("vbitrate", null, true),
        new("target-size", null, true),
        new("two-pass"),
        new("speed", null, true),
        new("depth", null, true),
        new("hdr", null, true),
        new("res", null, true),
        new("upscale"),
        new("upscaler", null, true),
        new("crop", null, true),
        new("rotate", null, true),
        new("fps", null, true),
        new("fps-mode", null, true),
        new("deinterlace", null, true),
        new("denoise", null, true),
        new("sharpen", null, true),
        new("deblock"),
        new("grayscale"),
        new("audio", null, true),
        new("acodec", null, true),
        new("mixdown", null, true),
        new("abitrate", null, true),
        new("subs", null, true),
        new("burn", null, true),
        new("no-sub-files"),
        new("start", null, true),
        new("end", null, true),
        new("no-chapters"),
        new("no-faststart"),
        new("no-gpu-decode"),
    ];

    public static VideoOptions Apply(ParsedArgs a, VideoOptions o)
    {
        if (a.Get("format") is { } f && VideoCatalog.FindContainer(f) is { } container && container != o.Container)
        {
            o = o with { Container = container };
            if (!container.Codecs.Contains(o.Codec)) o = o with { Codec = container.Codecs[0] };
            if (!container.AudioCodecs.Contains(o.AudioCodec)) o = o with { AudioCodec = AudioCodecChoice.Auto };
        }
        if (a.Get("vcodec") is { } vc)
        {
            var codec = vc.ToLowerInvariant() switch
            {
                "h264" or "avc" or "x264" => VideoCodec.H264,
                "h265" or "hevc" or "x265" => VideoCodec.Hevc,
                "av1" => VideoCodec.Av1,
                "vp9" => VideoCodec.Vp9,
                "prores" => VideoCodec.ProRes,
                "ffv1" => VideoCodec.Ffv1,
                "copy" => VideoCodec.Copy,
                _ => throw new UsageException($"--vcodec must be h264, h265, av1, vp9, prores, ffv1 or copy, not \"{vc}\"."),
            };
            if (!o.Container.Codecs.Contains(codec))
                throw new UsageException($"{o.Container.Name} can't hold {VideoCatalog.CodecName(codec)}. It takes: {string.Join(", ", o.Container.Codecs.Select(VideoCatalog.CodecName))}.");
            o = o with { Codec = codec };
        }
        if (a.Get("encoder") is { } enc)
            o = o with
            {
                Encoder = enc.ToLowerInvariant() switch
                {
                    "auto" => EncoderPreference.Auto,
                    "cpu" or "software" => EncoderPreference.Cpu,
                    "nvidia" or "nvenc" => EncoderPreference.Nvidia,
                    "amd" or "amf" => EncoderPreference.Amd,
                    "intel" or "qsv" => EncoderPreference.Intel,
                    _ => throw new UsageException($"--encoder must be auto, cpu, nvidia, amd or intel, not \"{enc}\"."),
                },
            };

        var rateOptions = new[] { "rf", "vbitrate", "target-size" }.Count(a.Has);
        if (rateOptions > 1) throw new UsageException("Use only one of --rf, --vbitrate and --target-size.");
        if (a.Get("rf") is { } rf) o = o with { RateControl = RateControl.ConstantQuality, Quality = Int(rf, "--rf", 0, 51) };
        if (a.Get("vbitrate") is { } vb) o = o with { RateControl = RateControl.AverageBitrate, BitrateKbps = Int(vb.TrimEnd('k', 'K'), "--vbitrate", 100, 200_000) };
        if (a.Get("target-size") is { } ts)
        {
            var v = ts.Trim().ToLowerInvariant();
            var scale = v.EndsWith("gb", StringComparison.Ordinal) ? 1024 : 1;
            v = v.TrimEnd('b', 'm', 'g').Trim();
            if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var mb) || mb <= 0)
                throw new UsageException($"--target-size must be a size such as 25MB or 1.5GB, not \"{ts}\".");
            o = o with { RateControl = RateControl.TargetSize, TargetSizeMb = mb * scale };
        }
        if (a.Has("two-pass")) o = o with { TwoPass = true };
        if (a.Get("speed") is { } sp) o = o with { Speed = Int(sp, "--speed", 1, 5) };
        if (a.Get("depth") is { } d)
            o = o with { Depth = d.ToLowerInvariant() switch { "source" or "keep" => ColorDepth.Source, "8" => ColorDepth.Eight, "10" => ColorDepth.Ten, _ => throw new UsageException("--depth must be source, 8 or 10.") } };
        if (a.Get("hdr") is { } h)
            o = o with { Hdr = h.ToLowerInvariant() switch { "keep" => HdrMode.Keep, "sdr" or "tonemap" => HdrMode.ToneMapToSdr, _ => throw new UsageException("--hdr must be keep or sdr.") } };
        if (a.Get("res") is { } res)
        {
            var r = res.ToLowerInvariant().TrimEnd('p');
            o = o with { MaxHeight = r is "source" or "keep" or "0" ? 0 : r == "4k" ? 2160 : Int(r, "--res", 144, 4320) };
        }
        if (a.Has("upscale")) o = o with { AllowUpscale = true };
        if (a.Get("upscaler") is { } up)
            o = o with
            {
                Upscaler = up.ToLowerInvariant() switch
                {
                    "standard" or "lanczos" => Upscaler.Standard,
                    "rtx" or "vsr" or "nvidia" => Upscaler.RtxVsr,
                    _ => throw new UsageException("--upscaler must be standard or rtx."),
                },
            };
        if (a.Get("crop") is { } crop)
        {
            var c = crop.ToLowerInvariant();
            if (c is "none" or "off") o = o with { Crop = CropMode.None };
            else if (c is "auto") o = o with { Crop = CropMode.Auto };
            else
            {
                var parts = c.Split(':');
                if (parts.Length != 4) throw new UsageException("--crop must be none, auto or top:bottom:left:right in pixels.");
                o = o with
                {
                    Crop = CropMode.Custom,
                    CustomCrop = new CropRect(Int(parts[0], "--crop", 0, 4000), Int(parts[1], "--crop", 0, 4000), Int(parts[2], "--crop", 0, 4000), Int(parts[3], "--crop", 0, 4000)),
                };
            }
        }
        if (a.Get("rotate") is { } rot)
            o = o with
            {
                Transform = rot.ToLowerInvariant() switch
                {
                    "0" or "none" => Transform.None,
                    "90" or "cw" => Transform.Rotate90,
                    "180" => Transform.Rotate180,
                    "270" or "-90" or "ccw" => Transform.Rotate270,
                    "hflip" => Transform.FlipHorizontal,
                    "vflip" => Transform.FlipVertical,
                    _ => throw new UsageException("--rotate must be 90, 180, 270, hflip or vflip."),
                },
            };
        if (a.Get("fps") is { } fps)
        {
            if (fps.Equals("source", StringComparison.OrdinalIgnoreCase)) o = o with { FrameRateMode = FrameRateMode.Same };
            else if (double.TryParse(fps, NumberStyles.Float, CultureInfo.InvariantCulture, out var rate) && rate is > 0 and <= 240)
                o = o with { FrameRate = rate, FrameRateMode = o.FrameRateMode == FrameRateMode.Same ? FrameRateMode.Peak : o.FrameRateMode };
            else throw new UsageException("--fps must be source or a frame rate such as 30 or 23.976.");
        }
        if (a.Get("fps-mode") is { } fm)
            o = o with { FrameRateMode = fm.ToLowerInvariant() switch { "constant" or "cfr" => FrameRateMode.Constant, "peak" => FrameRateMode.Peak, "source" or "same" => FrameRateMode.Same, _ => throw new UsageException("--fps-mode must be constant, peak or source.") } };
        if (a.Get("deinterlace") is { } di)
            o = o with { Deinterlace = di.ToLowerInvariant() switch { "off" => DeinterlaceMode.Off, "auto" => DeinterlaceMode.Auto, "on" or "always" => DeinterlaceMode.Always, _ => throw new UsageException("--deinterlace must be off, auto or on.") } };
        if (a.Get("denoise") is { } dn) o = o with { Denoise = Strength(dn, "--denoise") };
        if (a.Get("sharpen") is { } sh) o = o with { Sharpen = Strength(sh, "--sharpen") };
        if (a.Has("deblock")) o = o with { Deblock = true };
        if (a.Has("grayscale")) o = o with { Grayscale = true };

        if (a.Get("audio") is { } au)
        {
            var (sel, langs) = Tracks(au);
            o = o with { AudioTracks = sel, AudioLanguages = langs };
        }
        if (a.Get("acodec") is { } ac)
        {
            var choice = ac.ToLowerInvariant() switch
            {
                "auto" => AudioCodecChoice.Auto, "copy" => AudioCodecChoice.Copy, "aac" => AudioCodecChoice.Aac, "opus" => AudioCodecChoice.Opus,
                "ac3" => AudioCodecChoice.Ac3, "eac3" => AudioCodecChoice.Eac3, "flac" => AudioCodecChoice.Flac, "mp3" => AudioCodecChoice.Mp3,
                _ => throw new UsageException("--acodec must be auto, copy, aac, opus, ac3, eac3, flac or mp3."),
            };
            if (!o.Container.AudioCodecs.Contains(choice))
                throw new UsageException($"{o.Container.Name} can't hold {VideoCatalog.AudioCodecName(choice)} audio.");
            o = o with { AudioCodec = choice };
        }
        if (a.Get("mixdown") is { } mx)
            o = o with { Mixdown = mx.ToLowerInvariant() switch { "keep" => Mixdown.Keep, "mono" => Mixdown.Mono, "stereo" => Mixdown.Stereo, "5.1" or "surround" => Mixdown.Surround51, _ => throw new UsageException("--mixdown must be keep, mono, stereo or 5.1.") } };
        if (a.Get("abitrate") is { } ab) o = o with { AudioBitrateKbps = Int(ab.TrimEnd('k', 'K'), "--abitrate", 16, 1536) };
        if (a.Has("normalize")) o = o with { NormalizeAudio = true };

        if (a.Get("subs") is { } su)
        {
            var (sel, langs) = Tracks(su);
            o = o with { Subtitles = sel, SubtitleLanguages = langs };
        }
        if (a.Get("burn") is { } bu)
            o = o with { BurnIn = bu.ToLowerInvariant() switch { "none" => BurnIn.None, "forced" => BurnIn.Forced, "first" => BurnIn.First, _ => throw new UsageException("--burn must be none, forced or first.") } };
        if (a.Has("no-sub-files")) o = o with { IncludeSubtitleFiles = false };
        if (a.Get("start") is { } st) o = o with { Start = Time(st, "--start") };
        if (a.Get("end") is { } en) o = o with { End = Time(en, "--end") };
        if (o.Start is { } s && o.End is { } e && e <= s) throw new UsageException("--end must be after --start.");
        if (a.Has("no-chapters")) o = o with { KeepChapters = false };
        if (a.Has("no-tags")) o = o with { KeepMetadata = false };
        if (a.Has("no-faststart")) o = o with { WebOptimized = false };
        if (a.Has("no-gpu-decode")) o = o with { HardwareDecoding = false };
        return o;
    }

    private static (TrackSelection, string) Tracks(string value) => value.ToLowerInvariant() switch
    {
        "none" => (TrackSelection.None, ""),
        "first" => (TrackSelection.First, ""),
        "all" => (TrackSelection.All, ""),
        _ => (TrackSelection.Languages, value),
    };

    private static FilterStrength Strength(string v, string name) => v.ToLowerInvariant() switch
    {
        "off" or "none" => FilterStrength.Off,
        "light" => FilterStrength.Light,
        "medium" => FilterStrength.Medium,
        "strong" => FilterStrength.Strong,
        _ => throw new UsageException($"{name} must be off, light, medium or strong."),
    };

    private static int Int(string v, string name, int min, int max) =>
        int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= min && n <= max
            ? n
            : throw new UsageException($"{name} must be a whole number from {min} to {max}, not \"{v}\".");

    private static TimeSpan Time(string v, string name)
    {
        var parts = v.Trim().Split(':');
        double seconds = 0;
        if (parts.Length > 3) throw new UsageException($"{name} must be a time such as 90, 1:30 or 0:01:30.");
        foreach (var p in parts)
        {
            if (!double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || n < 0)
                throw new UsageException($"{name} must be a time such as 90, 1:30 or 0:01:30.");
            seconds = seconds * 60 + n;
        }
        return TimeSpan.FromSeconds(seconds);
    }
}
