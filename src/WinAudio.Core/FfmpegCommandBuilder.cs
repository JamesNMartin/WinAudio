using System.Globalization;

namespace WinAudio.Core;

public sealed record ConversionOptions
{
    public required AudioFormat Format { get; init; }
    /// <summary>Index into <see cref="AudioFormat.Presets"/>; -1 uses the format's default.</summary>
    public int PresetIndex { get; init; } = -1;
    /// <summary>Output sample rate in Hz; 0 keeps the source rate.</summary>
    public int SampleRate { get; init; }
    /// <summary>Output channel count; 0 keeps the source channels.</summary>
    public int Channels { get; init; }
    /// <summary>EBU R128 loudness normalization to -16 LUFS.</summary>
    public bool Normalize { get; init; }
    public bool KeepMetadata { get; init; } = true;
    public bool KeepCoverArt { get; init; } = true;
}

/// <summary>Turns a conversion request into an FFmpeg argument list.</summary>
public static class FfmpegCommandBuilder
{
    public static List<string> Build(string input, string output, MediaInfo info, ConversionOptions o)
    {
        if (info.AudioStreamIndex is not int audioIndex)
            throw new InvalidDataException("The file has no audio stream.");

        var f = o.Format;
        var preset = f.GetPreset(o.PresetIndex);
        var codec = ResolveCodec(preset.Codec ?? f.Codec, info);

        var args = new List<string>
        {
            "-hide_banner", "-nostdin", "-y", "-loglevel", "error", "-progress", "pipe:1", "-nostats",
            "-i", input,
            "-map", $"0:{audioIndex}",
        };

        if (o.KeepCoverArt && f.SupportsCoverArt && info.CoverStreamIndex is int cover)
            args.AddRange(["-map", $"0:{cover}", "-c:v", "copy", "-disposition:v:0", "attached_pic"]);

        args.AddRange(["-map_metadata", o.KeepMetadata ? "0" : "-1"]);
        // loudnorm resamples to 192 kHz internally, so set the rate explicitly when it runs.
        var rate = ResolveSampleRate(f, o.SampleRate, info.SampleRate, forceExplicit: o.Normalize);
        var ch = ResolveChannels(f, o.Channels, info.Channels);

        args.AddRange(["-c:a", codec]);
        args.AddRange(CapBitrate(preset.Args, f, rate ?? info.SampleRate, ch ?? info.Channels));
        args.AddRange(f.ExtraArgs);

        if (rate is int r) args.AddRange(["-ar", r.ToString(CultureInfo.InvariantCulture)]);
        if (ch is int c) args.AddRange(["-ac", c.ToString(CultureInfo.InvariantCulture)]);

        var filters = new List<string>();
        if (o.Normalize) filters.Add("loudnorm=I=-16:TP=-1.5:LRA=11");
        if (f.ChannelLayouts is { } layouts) filters.Add($"aformat=channel_layouts={layouts}");
        if (filters.Count > 0) args.AddRange(["-af", string.Join(',', filters)]);

        args.AddRange(["-f", f.Muxer, output]);
        return args;
    }

    /// <summary>Lowers a "-b:a NNNk" preset to what the encoder accepts at this rate and channel count.</summary>
    private static IEnumerable<string> CapBitrate(IReadOnlyList<string> presetArgs, AudioFormat f, int sampleRate, int channels)
    {
        var args = presetArgs.ToList();
        var i = args.IndexOf("-b:a");
        if (f.MaxKbps is null || i < 0 || i + 1 >= args.Count) return args;
        var value = args[i + 1];
        if (!value.EndsWith('k') || !double.TryParse(value[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var kbps))
            return args;
        var max = f.MaxKbps(sampleRate, channels);
        if (kbps > max) args[i + 1] = $"{max}k";
        return args;
    }

    /// <summary>Picks a PCM codec that keeps the source's bit depth.</summary>
    public static string ResolveCodec(string codec, MediaInfo info)
    {
        if (codec is not (AudioFormat.AutoPcmLittleEndian or AudioFormat.AutoPcmBigEndian))
            return codec;

        var e = codec == AudioFormat.AutoPcmBigEndian ? "be" : "le";
        var isFloat = info.Codec?.StartsWith("pcm_f", StringComparison.Ordinal) == true;
        if (isFloat && e == "le") return "pcm_f32le";

        // Lossy decoders (MP3, AAC, ...) report no bit depth: 16-bit is plenty.
        var bits = info.BitsPerSample ?? 0;
        if (bits <= 16) return $"pcm_s16{e}";
        if (bits <= 24) return $"pcm_s24{e}";
        return $"pcm_s32{e}";
    }

    /// <summary>The -ar value to pass, or null to keep the source rate.</summary>
    public static int? ResolveSampleRate(AudioFormat f, int requested, int source, bool forceExplicit = false)
    {
        var target = requested > 0 ? requested : source;
        if (f.SampleRates is { Count: > 0 } allowed)
        {
            if (target <= 0) target = 48000;
            if (!allowed.Contains(target))
            {
                var higher = allowed.Where(r => r >= target).ToList();
                target = higher.Count > 0 ? higher.Min() : allowed.Max();
            }
        }
        if (target <= 0) return null;
        return requested > 0 || forceExplicit || target != source ? target : null;
    }

    /// <summary>The -ac value to pass, or null to keep the source channels.</summary>
    public static int? ResolveChannels(AudioFormat f, int requested, int source)
    {
        if (f.FixedChannels is int fixedCount) return fixedCount;
        var target = requested > 0 ? requested : source;
        if (target > f.MaxChannels) target = f.MaxChannels;
        if (target <= 0) return null;
        return requested > 0 || target != source ? target : null;
    }
}
