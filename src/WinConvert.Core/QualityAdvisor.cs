using System.Globalization;
using System.Text.RegularExpressions;

namespace WinConvert.Core;

public static partial class QualityAdvisor
{
    private static readonly HashSet<string> LossyCodecs = new(StringComparer.OrdinalIgnoreCase)
    {
        "mp1", "mp2", "mp3", "mp3float", "mp2float", "mp3adu", "mp3on4", "aac", "aac_latm", "aac_fixed", "vorbis", "opus",
        "wmav1", "wmav2", "wmapro", "wmavoice", "ac3", "ac3_fixed", "eac3", "amr_nb", "amrnb", "amr_wb", "amrwb",
        "speex", "gsm", "gsm_ms", "ra_144", "ra_288", "cook", "atrac1", "atrac3", "atrac3al", "atrac3p", "atrac3pal",
        "atrac9", "sbc", "aptx", "aptx_hd", "lc3", "g723_1", "g729", "ilbc", "qcelp", "evrc", "sipr", "nellymoser",
        "musepack7", "musepack8", "twinvq", "codec2", "dfpwm", "qdm2", "qdmc", "imc", "binkaudio_dct", "binkaudio_rdft",
        "acelp.kelvin", "dss_sp", "truespeech", "metasound", "on2avc", "ralf", "hcom", "xma1", "xma2",
    };

    public static bool IsLossy(MediaInfo info) =>
        info.Codec is { } c && (LossyCodecs.Contains(c) || c.StartsWith("adpcm_", StringComparison.OrdinalIgnoreCase));

    public static double? TargetKbps(AudioFormat format, int presetIndex)
    {
        if (format.Lossless) return null;
        var preset = format.GetPreset(presetIndex);
        if (KbpsInLabel().Match(preset.Label) is { Success: true } m)
            return double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var i = preset.Args.ToList().IndexOf("-b:a");
        if (i >= 0 && i + 1 < preset.Args.Count)
        {
            var v = preset.Args[i + 1].ToLowerInvariant();
            var scale = v.EndsWith('k') ? 1.0 : 0.001;
            if (double.TryParse(v.TrimEnd('k'), NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return n * scale;
        }
        return null;
    }

    public static string? CheckFile(MediaInfo source, AudioFormat target, int presetIndex)
    {
        if (!source.HasAudio || !IsLossy(source)) return null;
        var codec = MediaInfo.CodecDisplayName(source.Codec!);
        if (target.Lossless)
            return $"Already compressed as {codec}, so it won't sound better as {target.Name}";
        if (TargetKbps(target, presetIndex) is { } targetKbps && SourceKbps(source) is { } sourceKbps && targetKbps > sourceKbps * 1.1 + 8)
            return $"{codec} at ~{sourceKbps:0} kbps, so it won't sound better at ~{targetKbps:0.#} kbps";
        return null;
    }

    public static string? Advise(IEnumerable<MediaInfo> sources, AudioFormat target, int presetIndex)
    {
        var flagged = sources.Where(s => CheckFile(s, target, presetIndex) is not null).ToList();
        if (flagged.Count == 0) return null;
        var one = flagged.Count == 1;

        if (target.Lossless)
        {
            var codecs = string.Join(", ", flagged.Select(s => MediaInfo.CodecDisplayName(s.Codec!)).Distinct().Order().Take(4));
            var subject = one ? $"This file is already compressed ({codecs})." : $"{flagged.Count} of these files are already compressed ({codecs}).";
            return $"{subject} Saving {(one ? "it" : "them")} as {target.Name} makes bigger files but can't bring back " +
                   "what that compression removed. For the best quality, convert from lossless originals.";
        }

        var lowest = flagged.Min(s => SourceKbps(s)!.Value);
        var subjectLower = one
            ? $"This file was compressed at about {lowest:0} kbps."
            : $"{flagged.Count} files were compressed at lower bitrates (down to about {lowest:0} kbps).";
        return $"{subjectLower} Saving at ~{TargetKbps(target, presetIndex):0.#} kbps makes bigger files, not better sound. " +
               "Choose a quality at or below the original's.";
    }

    private static double? SourceKbps(MediaInfo s) => s.AudioBitRate is > 0 ? s.AudioBitRate.Value / 1000.0 : null;

    [GeneratedRegex(@"(\d+(?:\.\d+)?)\s*kbps", RegexOptions.IgnoreCase)]
    private static partial Regex KbpsInLabel();
}
