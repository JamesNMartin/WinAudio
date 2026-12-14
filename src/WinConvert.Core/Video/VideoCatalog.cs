using System.Globalization;

namespace WinConvert.Core.Video;

public static class VideoCatalog
{
    private static readonly AudioCodecChoice[] AllAudio =
        [AudioCodecChoice.Auto, AudioCodecChoice.Copy, AudioCodecChoice.Aac, AudioCodecChoice.Opus, AudioCodecChoice.Ac3,
         AudioCodecChoice.Eac3, AudioCodecChoice.Flac, AudioCodecChoice.Mp3];

    public static IReadOnlyList<VideoContainer> Containers { get; } =
    [
        new("mp4", "MP4", "mp4", "mp4",
            [VideoCodec.H264, VideoCodec.Hevc, VideoCodec.Av1, VideoCodec.Vp9, VideoCodec.Copy],
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "aac", "mp3", "ac3", "eac3", "alac", "opus", "flac" },
            [AudioCodecChoice.Auto, AudioCodecChoice.Copy, AudioCodecChoice.Aac, AudioCodecChoice.Opus, AudioCodecChoice.Ac3,
             AudioCodecChoice.Eac3, AudioCodecChoice.Flac, AudioCodecChoice.Mp3],
            "mov_text", false, true,
            "Plays on almost everything: phones, TVs, browsers and editors."),
        new("mkv", "MKV (Matroska)", "mkv", "matroska",
            [VideoCodec.H264, VideoCodec.Hevc, VideoCodec.Av1, VideoCodec.Vp9, VideoCodec.Ffv1, VideoCodec.Copy],
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "*" },
            AllAudio, "ass", true, true,
            "Keeps every audio and subtitle track. Best for media servers and PCs."),
        new("webm", "WebM", "webm", "webm",
            [VideoCodec.Av1, VideoCodec.Vp9, VideoCodec.Copy],
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "opus", "vorbis" },
            [AudioCodecChoice.Auto, AudioCodecChoice.Copy, AudioCodecChoice.Opus],
            "webvtt", false, true,
            "Open format for the web. AV1 or VP9 video with Opus audio."),
        new("mov", "MOV (QuickTime)", "mov", "mov",
            [VideoCodec.H264, VideoCodec.Hevc, VideoCodec.ProRes, VideoCodec.Copy],
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "aac", "mp3", "ac3", "alac", "pcm_s16le", "pcm_s24le" },
            [AudioCodecChoice.Auto, AudioCodecChoice.Copy, AudioCodecChoice.Aac, AudioCodecChoice.Ac3, AudioCodecChoice.Mp3],
            "mov_text", false, true,
            "For Apple software and video editors. Supports ProRes."),
    ];

    public static VideoContainer? FindContainer(string id) =>
        Containers.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<VideoEncoder> Encoders { get; } =
    [
        new("x264", "libx264", VideoCodec.H264, EncoderVendor.Cpu, "x264 (CPU)", true),
        new("h264_nvenc", "h264_nvenc", VideoCodec.H264, EncoderVendor.Nvidia, "NVIDIA NVENC", false),
        new("h264_amf", "h264_amf", VideoCodec.H264, EncoderVendor.Amd, "AMD AMF", false),
        new("h264_qsv", "h264_qsv", VideoCodec.H264, EncoderVendor.Intel, "Intel Quick Sync", false),
        new("x265", "libx265", VideoCodec.Hevc, EncoderVendor.Cpu, "x265 (CPU)", true),
        new("hevc_nvenc", "hevc_nvenc", VideoCodec.Hevc, EncoderVendor.Nvidia, "NVIDIA NVENC", true),
        new("hevc_amf", "hevc_amf", VideoCodec.Hevc, EncoderVendor.Amd, "AMD AMF", true),
        new("hevc_qsv", "hevc_qsv", VideoCodec.Hevc, EncoderVendor.Intel, "Intel Quick Sync", true),
        new("svtav1", "libsvtav1", VideoCodec.Av1, EncoderVendor.Cpu, "SVT-AV1 (CPU)", true),
        new("av1_nvenc", "av1_nvenc", VideoCodec.Av1, EncoderVendor.Nvidia, "NVIDIA NVENC", true),
        new("av1_amf", "av1_amf", VideoCodec.Av1, EncoderVendor.Amd, "AMD AMF", true),
        new("av1_qsv", "av1_qsv", VideoCodec.Av1, EncoderVendor.Intel, "Intel Quick Sync", true),
        new("vp9", "libvpx-vp9", VideoCodec.Vp9, EncoderVendor.Cpu, "libvpx (CPU)", true),
        new("vp9_qsv", "vp9_qsv", VideoCodec.Vp9, EncoderVendor.Intel, "Intel Quick Sync", true),
        new("prores", "prores_ks", VideoCodec.ProRes, EncoderVendor.Cpu, "ProRes (CPU)", true),
        new("ffv1", "ffv1", VideoCodec.Ffv1, EncoderVendor.Cpu, "FFV1 (CPU)", true),
    ];

    public static string CodecName(VideoCodec codec) => codec switch
    {
        VideoCodec.H264 => "H.264 (AVC)",
        VideoCodec.Hevc => "H.265 (HEVC)",
        VideoCodec.Av1 => "AV1",
        VideoCodec.Vp9 => "VP9",
        VideoCodec.ProRes => "Apple ProRes",
        VideoCodec.Ffv1 => "FFV1 (lossless)",
        VideoCodec.Copy => "Keep original (no re-encoding)",
        _ => codec.ToString(),
    };

    public static string CodecDescription(VideoCodec codec) => codec switch
    {
        VideoCodec.H264 => "Plays everywhere. Larger files than newer codecs.",
        VideoCodec.Hevc => "About half the size of H.264 at the same quality. Supports HDR.",
        VideoCodec.Av1 => "Smallest files. Needs a recent device to play smoothly. Supports HDR.",
        VideoCodec.Vp9 => "Open codec used by YouTube and browsers.",
        VideoCodec.ProRes => "Editing format. Very large files, fast to edit.",
        VideoCodec.Ffv1 => "Exact copy of every frame for archiving. Very large files.",
        VideoCodec.Copy => "Copies the video as-is into the new container. Fast, no quality loss; picture and filter settings don't apply.",
        _ => "",
    };

    public static string VendorName(EncoderPreference p) => p switch
    {
        EncoderPreference.Auto => "Automatic (GPU when available)",
        EncoderPreference.Cpu => "CPU (best quality for the size)",
        EncoderPreference.Nvidia => "NVIDIA GPU (NVENC)",
        EncoderPreference.Amd => "AMD GPU (AMF)",
        EncoderPreference.Intel => "Intel GPU (Quick Sync)",
        _ => p.ToString(),
    };

    public static VideoEncoder? ResolveEncoder(VideoCodec codec, EncoderPreference preference, IReadOnlySet<string> working)
    {
        if (codec == VideoCodec.Copy) return null;
        var candidates = Encoders.Where(e => e.Codec == codec && working.Contains(e.FfmpegName)).ToList();
        VideoEncoder? Pick(EncoderVendor v) => candidates.FirstOrDefault(e => e.Vendor == v);
        return preference switch
        {
            EncoderPreference.Cpu => Pick(EncoderVendor.Cpu),
            EncoderPreference.Nvidia => Pick(EncoderVendor.Nvidia) ?? Pick(EncoderVendor.Cpu),
            EncoderPreference.Amd => Pick(EncoderVendor.Amd) ?? Pick(EncoderVendor.Cpu),
            EncoderPreference.Intel => Pick(EncoderVendor.Intel) ?? Pick(EncoderVendor.Cpu),
            _ => Pick(EncoderVendor.Nvidia) ?? Pick(EncoderVendor.Amd) ?? Pick(EncoderVendor.Intel) ?? Pick(EncoderVendor.Cpu),
        };
    }

    public static (int Min, int Max) QualityRange => (0, 51);

    public static string QualityLabel(int q) => q switch
    {
        <= 14 => "near lossless, very large",
        <= 18 => "excellent",
        <= 21 => "high",
        <= 24 => "balanced",
        <= 28 => "smaller files",
        _ => "smallest, visible loss",
    };

    public static IEnumerable<string> QualityArgs(VideoEncoder e, int q, VideoCodec codec)
    {
        var s = q.ToString(CultureInfo.InvariantCulture);
        string Scaled(double factor, int max) => Math.Clamp((int)Math.Round(q * factor), 0, max).ToString(CultureInfo.InvariantCulture);
        return e.FfmpegName switch
        {
            "libx264" or "libx265" => ["-crf", s],
            "libsvtav1" => ["-crf", Scaled(30.0 / 22, 63)],
            "libvpx-vp9" => ["-crf", Scaled(31.0 / 22, 63), "-b:v", "0"],
            "h264_nvenc" or "hevc_nvenc" => ["-rc", "vbr", "-cq", Math.Clamp(q + 2, 1, 51).ToString(CultureInfo.InvariantCulture), "-b:v", "0"],
            "av1_nvenc" => ["-rc", "vbr", "-cq", Scaled(32.0 / 22, 63), "-b:v", "0"],
            "h264_amf" or "hevc_amf" => ["-rc", "cqp", "-qp_i", s, "-qp_p", Math.Min(q + 2, 51).ToString(CultureInfo.InvariantCulture),
                "-qp_b", Math.Min(q + 4, 51).ToString(CultureInfo.InvariantCulture)],
            "av1_amf" => ["-rc", "cqp", "-qp_i", Scaled(120.0 / 22, 255), "-qp_p", Scaled(130.0 / 22, 255)],
            "h264_qsv" or "hevc_qsv" => ["-global_quality", Math.Clamp(q, 1, 51).ToString(CultureInfo.InvariantCulture)],
            "av1_qsv" => ["-global_quality", Scaled(110.0 / 22, 255)],
            "vp9_qsv" => ["-global_quality", Scaled(110.0 / 22, 255)],
            _ => [],
        };
    }

    public static IEnumerable<string> SpeedArgs(VideoEncoder e, int speed)
    {
        var i = Math.Clamp(speed, 1, 5) - 1;
        return e.FfmpegName switch
        {
            "libx264" or "libx265" => ["-preset", new[] { "veryfast", "faster", "fast", "slow", "slower" }[i]],
            "libsvtav1" => ["-preset", new[] { "12", "10", "8", "6", "4" }[i]],
            "libvpx-vp9" => ["-deadline", "good", "-cpu-used", new[] { "8", "6", "4", "2", "1" }[i], "-row-mt", "1"],
            "h264_nvenc" or "hevc_nvenc" or "av1_nvenc" => ["-preset", new[] { "p1", "p3", "p5", "p6", "p7" }[i], "-tune", "hq"],
            "h264_amf" or "hevc_amf" => ["-quality", new[] { "speed", "speed", "balanced", "quality", "quality" }[i]],
            "av1_amf" => ["-quality", new[] { "speed", "speed", "balanced", "quality", "high_quality" }[i]],
            "h264_qsv" or "hevc_qsv" or "av1_qsv" or "vp9_qsv" => ["-preset", new[] { "veryfast", "faster", "medium", "slow", "veryslow" }[i]],
            _ => [],
        };
    }

    public static string SpeedName(int speed) => Math.Clamp(speed, 1, 5) switch
    {
        1 => "Fastest",
        2 => "Fast",
        3 => "Balanced",
        4 => "Slow (smaller files)",
        _ => "Slowest (smallest files)",
    };

    public static bool SupportsTwoPass(VideoEncoder e) => e.FfmpegName is "libx264" or "libx265" or "libvpx-vp9";

    public static (int Width, int Height) ResolutionBox(int maxHeight) => maxHeight switch
    {
        2160 => (3840, 2160),
        1440 => (2560, 1440),
        1080 => (1920, 1080),
        720 => (1280, 720),
        576 => (1024, 576),
        480 => (854, 480),
        360 => (640, 360),
        <= 0 => (0, 0),
        _ => ((int)Math.Round(maxHeight * 16.0 / 9 / 2) * 2, maxHeight),
    };

    public static IReadOnlyList<(string Label, int Height)> Resolutions { get; } =
    [
        ("Same as source", 0), ("4K (2160p)", 2160), ("1440p", 1440), ("1080p (Full HD)", 1080), ("720p (HD)", 720),
        ("576p", 576), ("480p", 480), ("360p", 360),
    ];

    public static IReadOnlyList<double> FrameRates { get; } = [23.976, 24, 25, 29.97, 30, 50, 59.94, 60];

    public static string AudioCodecName(AudioCodecChoice c) => c switch
    {
        AudioCodecChoice.Auto => "Automatic (keep when possible)",
        AudioCodecChoice.Copy => "Keep original (passthrough)",
        AudioCodecChoice.Aac => "AAC",
        AudioCodecChoice.Opus => "Opus",
        AudioCodecChoice.Ac3 => "Dolby Digital (AC-3)",
        AudioCodecChoice.Eac3 => "Dolby Digital Plus (E-AC-3)",
        AudioCodecChoice.Flac => "FLAC (lossless)",
        AudioCodecChoice.Mp3 => "MP3",
        _ => c.ToString(),
    };
}
