namespace WinConvert.Core.Video;

public sealed class VideoSettingsData
{
    public string Container { get; set; } = "mp4";
    public VideoCodec Codec { get; set; } = VideoCodec.H264;
    public EncoderPreference Encoder { get; set; } = EncoderPreference.Auto;
    public RateControl RateControl { get; set; } = RateControl.ConstantQuality;
    public int Quality { get; set; } = 22;
    public int BitrateKbps { get; set; } = 6000;
    public double TargetSizeMb { get; set; } = 100;
    public bool TwoPass { get; set; }
    public int Speed { get; set; } = 3;
    public ColorDepth Depth { get; set; } = ColorDepth.Source;
    public HdrMode Hdr { get; set; } = HdrMode.Keep;
    public int MaxHeight { get; set; }
    public bool AllowUpscale { get; set; }
    public CropMode Crop { get; set; } = CropMode.None;
    public int CropTop { get; set; }
    public int CropBottom { get; set; }
    public int CropLeft { get; set; }
    public int CropRight { get; set; }
    public Transform Transform { get; set; }
    public FrameRateMode FrameRateMode { get; set; }
    public double FrameRate { get; set; } = 30;
    public DeinterlaceMode Deinterlace { get; set; } = DeinterlaceMode.Auto;
    public FilterStrength Denoise { get; set; }
    public FilterStrength Sharpen { get; set; }
    public bool Deblock { get; set; }
    public bool Grayscale { get; set; }
    public TrackSelection AudioTracks { get; set; } = TrackSelection.All;
    public string AudioLanguages { get; set; } = "";
    public AudioCodecChoice AudioCodec { get; set; } = AudioCodecChoice.Auto;
    public Mixdown Mixdown { get; set; }
    public int AudioBitrateKbps { get; set; }
    public bool NormalizeAudio { get; set; }
    public TrackSelection Subtitles { get; set; } = TrackSelection.All;
    public string SubtitleLanguages { get; set; } = "";
    public BurnIn BurnIn { get; set; }
    public bool IncludeSubtitleFiles { get; set; } = true;
    public bool KeepChapters { get; set; } = true;
    public bool KeepMetadata { get; set; } = true;
    public bool WebOptimized { get; set; } = true;
    public bool HardwareDecoding { get; set; } = true;
    public Upscaler Upscaler { get; set; } = Upscaler.Standard;

    public VideoOptions ToOptions() => new()
    {
        Container = VideoCatalog.FindContainer(Container) ?? VideoCatalog.Containers[0],
        Codec = Codec, Encoder = Encoder, RateControl = RateControl, Quality = Quality, BitrateKbps = BitrateKbps,
        TargetSizeMb = TargetSizeMb, TwoPass = TwoPass, Speed = Speed, Depth = Depth, Hdr = Hdr, MaxHeight = MaxHeight,
        AllowUpscale = AllowUpscale, Crop = Crop, CustomCrop = new CropRect(CropTop, CropBottom, CropLeft, CropRight),
        Transform = Transform, FrameRateMode = FrameRateMode, FrameRate = FrameRate, Deinterlace = Deinterlace,
        Denoise = Denoise, Sharpen = Sharpen, Deblock = Deblock, Grayscale = Grayscale, AudioTracks = AudioTracks,
        AudioLanguages = AudioLanguages, AudioCodec = AudioCodec, Mixdown = Mixdown, AudioBitrateKbps = AudioBitrateKbps,
        NormalizeAudio = NormalizeAudio, Subtitles = Subtitles, SubtitleLanguages = SubtitleLanguages, BurnIn = BurnIn,
        IncludeSubtitleFiles = IncludeSubtitleFiles, KeepChapters = KeepChapters, KeepMetadata = KeepMetadata,
        WebOptimized = WebOptimized, HardwareDecoding = HardwareDecoding, Upscaler = Upscaler,
    };

    public static VideoSettingsData From(VideoOptions o) => new()
    {
        Container = o.Container.Id, Codec = o.Codec, Encoder = o.Encoder, RateControl = o.RateControl, Quality = o.Quality,
        BitrateKbps = o.BitrateKbps, TargetSizeMb = o.TargetSizeMb, TwoPass = o.TwoPass, Speed = o.Speed, Depth = o.Depth,
        Hdr = o.Hdr, MaxHeight = o.MaxHeight, AllowUpscale = o.AllowUpscale, Crop = o.Crop, CropTop = o.CustomCrop.Top,
        CropBottom = o.CustomCrop.Bottom, CropLeft = o.CustomCrop.Left, CropRight = o.CustomCrop.Right, Transform = o.Transform,
        FrameRateMode = o.FrameRateMode, FrameRate = o.FrameRate, Deinterlace = o.Deinterlace, Denoise = o.Denoise,
        Sharpen = o.Sharpen, Deblock = o.Deblock, Grayscale = o.Grayscale, AudioTracks = o.AudioTracks,
        AudioLanguages = o.AudioLanguages, AudioCodec = o.AudioCodec, Mixdown = o.Mixdown, AudioBitrateKbps = o.AudioBitrateKbps,
        NormalizeAudio = o.NormalizeAudio, Subtitles = o.Subtitles, SubtitleLanguages = o.SubtitleLanguages, BurnIn = o.BurnIn,
        IncludeSubtitleFiles = o.IncludeSubtitleFiles, KeepChapters = o.KeepChapters, KeepMetadata = o.KeepMetadata,
        WebOptimized = o.WebOptimized, HardwareDecoding = o.HardwareDecoding, Upscaler = o.Upscaler,
    };
}
