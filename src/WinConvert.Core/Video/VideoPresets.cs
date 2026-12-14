namespace WinConvert.Core.Video;

public sealed record VideoPreset(string Category, string Name, string Description, VideoOptions Options)
{
    public override string ToString() => Name;
}

public static class VideoPresets
{
    private static VideoContainer C(string id) => VideoCatalog.FindContainer(id)!;

    private static VideoOptions Mp4(VideoCodec codec, int quality, int maxHeight, int speed = 3) => new()
    {
        Container = C("mp4"), Codec = codec, Quality = quality, MaxHeight = maxHeight, Speed = speed,
        AudioTracks = TrackSelection.First, Subtitles = TrackSelection.None, BurnIn = BurnIn.Forced,
    };

    public static IReadOnlyList<VideoPreset> All { get; } =
    [
        new("General", "Fast 1080p", "H.264 MP4 up to 1080p. Quick, good quality, plays everywhere.",
            Mp4(VideoCodec.H264, 22, 1080, 2)),
        new("General", "HQ 1080p", "H.264 MP4 up to 1080p at higher quality.",
            Mp4(VideoCodec.H264, 20, 1080, 4) with { AudioTracks = TrackSelection.All, Subtitles = TrackSelection.All }),
        new("General", "Super HQ 1080p", "H.264 MP4 up to 1080p, near-transparent quality. Large files.",
            Mp4(VideoCodec.H264, 18, 1080, 5) with { AudioTracks = TrackSelection.All, Subtitles = TrackSelection.All }),
        new("General", "Fast 720p", "H.264 MP4 up to 720p.", Mp4(VideoCodec.H264, 22, 720, 2)),
        new("General", "Fast 480p", "H.264 MP4 up to 480p. Small files.", Mp4(VideoCodec.H264, 22, 480, 2)),
        new("General", "Fast 4K (H.265)", "H.265 MP4 up to 2160p, keeps HDR.", Mp4(VideoCodec.Hevc, 22, 2160, 2)),
        new("General", "HQ 4K (H.265)", "H.265 MP4 up to 2160p at higher quality, keeps HDR.",
            Mp4(VideoCodec.Hevc, 20, 2160, 4) with { AudioTracks = TrackSelection.All, Subtitles = TrackSelection.All }),

        new("Web", "Discord (under 10 MB)", "Fits Discord's free upload limit. 720p H.264.",
            Mp4(VideoCodec.H264, 22, 720, 3) with { RateControl = RateControl.TargetSize, TargetSizeMb = 9.5, AudioBitrateKbps = 96, Mixdown = Mixdown.Stereo }),
        new("Web", "Discord Nitro (under 50 MB)", "1080p H.264 under 50 MB.",
            Mp4(VideoCodec.H264, 22, 1080, 3) with { RateControl = RateControl.TargetSize, TargetSizeMb = 48, Mixdown = Mixdown.Stereo }),
        new("Web", "Email (under 25 MB)", "720p H.264 under 25 MB.",
            Mp4(VideoCodec.H264, 22, 720, 3) with { RateControl = RateControl.TargetSize, TargetSizeMb = 24, Mixdown = Mixdown.Stereo }),
        new("Web", "YouTube upload (1080p)", "High-quality H.264 for uploading. YouTube re-encodes it anyway.",
            Mp4(VideoCodec.H264, 18, 1080, 4) with { AudioBitrateKbps = 320, Mixdown = Mixdown.Stereo }),
        new("Web", "YouTube upload (4K)", "High-quality H.265 for uploading 4K or HDR.",
            Mp4(VideoCodec.Hevc, 18, 2160, 4) with { AudioBitrateKbps = 320 }),
        new("Web", "Web (VP9 WebM)", "VP9 with Opus for websites.",
            new VideoOptions { Container = C("webm"), Codec = VideoCodec.Vp9, Quality = 24, MaxHeight = 1080, Speed = 3, AudioTracks = TrackSelection.First, Subtitles = TrackSelection.None }),
        new("Web", "Web (AV1 WebM)", "AV1 with Opus. Smallest files for modern browsers.",
            new VideoOptions { Container = C("webm"), Codec = VideoCodec.Av1, Quality = 24, MaxHeight = 1080, Speed = 3, AudioTracks = TrackSelection.First, Subtitles = TrackSelection.None }),

        new("Devices", "Apple 1080p (iPhone, iPad, Mac)", "H.264 MP4 with AAC stereo.",
            Mp4(VideoCodec.H264, 21, 1080, 3) with { Mixdown = Mixdown.Stereo, AudioCodec = AudioCodecChoice.Aac, Subtitles = TrackSelection.All }),
        new("Devices", "Apple 4K HDR (Apple TV 4K)", "H.265 MP4, keeps HDR and surround sound.",
            Mp4(VideoCodec.Hevc, 21, 2160, 3) with { AudioTracks = TrackSelection.All, Subtitles = TrackSelection.All }),
        new("Devices", "Android 1080p", "H.264 MP4 with AAC stereo.",
            Mp4(VideoCodec.H264, 22, 1080, 3) with { Mixdown = Mixdown.Stereo, AudioCodec = AudioCodecChoice.Aac }),
        new("Devices", "Android 720p (small)", "H.264 MP4, 720p. Saves storage.",
            Mp4(VideoCodec.H264, 23, 720, 3) with { Mixdown = Mixdown.Stereo, AudioCodec = AudioCodecChoice.Aac }),
        new("Devices", "Chromecast / Google TV 4K HDR", "H.265 MKV, keeps HDR and every track.",
            new VideoOptions { Container = C("mkv"), Codec = VideoCodec.Hevc, Quality = 21, MaxHeight = 2160, Speed = 3 }),
        new("Devices", "Smart TV 1080p", "H.264 MKV with every audio and subtitle track.",
            new VideoOptions { Container = C("mkv"), Codec = VideoCodec.H264, Quality = 21, MaxHeight = 1080, Speed = 3 }),
        new("Devices", "Game console 1080p (Xbox, PlayStation)", "H.264 MP4 with AAC.",
            Mp4(VideoCodec.H264, 21, 1080, 3) with { AudioCodec = AudioCodecChoice.Aac }),

        new("Matroska", "H.265 MKV 1080p", "H.265, keeps every audio and subtitle track.",
            new VideoOptions { Container = C("mkv"), Codec = VideoCodec.Hevc, Quality = 22, MaxHeight = 1080, Speed = 3 }),
        new("Matroska", "H.265 MKV 2160p HDR", "H.265 10-bit 4K, keeps HDR and every track.",
            new VideoOptions { Container = C("mkv"), Codec = VideoCodec.Hevc, Quality = 22, MaxHeight = 2160, Speed = 3, Depth = ColorDepth.Ten }),
        new("Matroska", "AV1 MKV 1080p", "AV1, about 30% smaller than H.265. Keeps every track.",
            new VideoOptions { Container = C("mkv"), Codec = VideoCodec.Av1, Quality = 24, MaxHeight = 1080, Speed = 3 }),
        new("Matroska", "AV1 MKV 2160p HDR", "AV1 10-bit 4K, keeps HDR and every track.",
            new VideoOptions { Container = C("mkv"), Codec = VideoCodec.Av1, Quality = 24, MaxHeight = 2160, Speed = 3, Depth = ColorDepth.Ten }),
        new("Matroska", "H.264 MKV 1080p", "H.264, keeps every audio and subtitle track.",
            new VideoOptions { Container = C("mkv"), Codec = VideoCodec.H264, Quality = 21, MaxHeight = 1080, Speed = 3 }),

        new("Production", "ProRes 422 HQ (editing)", "Apple ProRes 422 HQ in MOV with 320 kbps AAC audio. For video editors.",
            new VideoOptions { Container = C("mov"), Codec = VideoCodec.ProRes, AudioCodec = AudioCodecChoice.Aac, AudioBitrateKbps = 320, Subtitles = TrackSelection.None, HardwareDecoding = false }),
        new("Production", "FFV1 lossless archive", "Bit-exact lossless video in MKV. Huge files.",
            new VideoOptions { Container = C("mkv"), Codec = VideoCodec.Ffv1, AudioCodec = AudioCodecChoice.Flac, HardwareDecoding = false }),

        new("Remux", "Change container to MP4 (no re-encode)", "Copies video and compatible audio into MP4. Fast, no quality loss.",
            new VideoOptions { Container = C("mp4"), Codec = VideoCodec.Copy }),
        new("Remux", "Change container to MKV (no re-encode)", "Copies every track into MKV. Fast, no quality loss.",
            new VideoOptions { Container = C("mkv"), Codec = VideoCodec.Copy }),
    ];

    public static VideoPreset Default => All[0];

    public static VideoPreset? Find(string name) =>
        All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
}
