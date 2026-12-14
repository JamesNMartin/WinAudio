namespace WinConvert.Core.Video;

public enum VideoCodec { H264, Hevc, Av1, Vp9, ProRes, Ffv1, Copy }

public enum EncoderVendor { Cpu, Nvidia, Amd, Intel }

public enum EncoderPreference { Auto, Cpu, Nvidia, Amd, Intel }

public enum RateControl { ConstantQuality, AverageBitrate, TargetSize }

public enum ColorDepth { Source, Eight, Ten }

public enum HdrMode { Keep, ToneMapToSdr }

public enum CropMode { None, Auto, Custom }

public enum Transform { None, Rotate90, Rotate180, Rotate270, FlipHorizontal, FlipVertical }

public enum FrameRateMode { Same, Constant, Peak }

public enum FilterStrength { Off, Light, Medium, Strong }

public enum DeinterlaceMode { Off, Auto, Always }

public enum TrackSelection { None, First, All, Languages }

public enum AudioCodecChoice { Auto, Copy, Aac, Opus, Ac3, Eac3, Flac, Mp3 }

public enum Mixdown { Keep, Mono, Stereo, Surround51 }

public enum BurnIn { None, Forced, First }

public sealed record VideoContainer(
    string Id, string Name, string Extension, string Muxer,
    IReadOnlyList<VideoCodec> Codecs,
    IReadOnlySet<string> AudioPassthrough,
    IReadOnlyList<AudioCodecChoice> AudioCodecs,
    string? TextSubtitleCodec,
    bool BitmapSubtitles,
    bool Chapters,
    string Description)
{
    public override string ToString() => Name;
}

public sealed record VideoEncoder(
    string Id, string FfmpegName, VideoCodec Codec, EncoderVendor Vendor, string Name, bool TenBit)
{
    public bool IsHardware => Vendor != EncoderVendor.Cpu;
    public override string ToString() => Name;
}

public sealed record CropRect(int Top, int Bottom, int Left, int Right)
{
    public static readonly CropRect Zero = new(0, 0, 0, 0);
    public bool IsZero => Top == 0 && Bottom == 0 && Left == 0 && Right == 0;
}

public sealed record VideoOptions
{
    public required VideoContainer Container { get; init; }
    public VideoCodec Codec { get; init; } = VideoCodec.H264;
    public EncoderPreference Encoder { get; init; } = EncoderPreference.Auto;
    public RateControl RateControl { get; init; } = RateControl.ConstantQuality;
    public int Quality { get; init; } = 22;
    public int BitrateKbps { get; init; } = 6000;
    public double TargetSizeMb { get; init; } = 100;
    public bool TwoPass { get; init; }
    public int Speed { get; init; } = 3;
    public ColorDepth Depth { get; init; } = ColorDepth.Source;
    public HdrMode Hdr { get; init; } = HdrMode.Keep;
    public int MaxWidth { get; init; }
    public int MaxHeight { get; init; }
    public bool AllowUpscale { get; init; }
    public CropMode Crop { get; init; } = CropMode.None;
    public CropRect CustomCrop { get; init; } = CropRect.Zero;
    public Transform Transform { get; init; } = Transform.None;
    public FrameRateMode FrameRateMode { get; init; } = FrameRateMode.Same;
    public double FrameRate { get; init; } = 30;
    public DeinterlaceMode Deinterlace { get; init; } = DeinterlaceMode.Auto;
    public FilterStrength Denoise { get; init; }
    public FilterStrength Sharpen { get; init; }
    public bool Deblock { get; init; }
    public bool Grayscale { get; init; }

    public TrackSelection AudioTracks { get; init; } = TrackSelection.All;
    public string AudioLanguages { get; init; } = "";
    public AudioCodecChoice AudioCodec { get; init; } = AudioCodecChoice.Auto;
    public Mixdown Mixdown { get; init; } = Mixdown.Keep;
    public int AudioBitrateKbps { get; init; }
    public bool NormalizeAudio { get; init; }

    public TrackSelection Subtitles { get; init; } = TrackSelection.All;
    public string SubtitleLanguages { get; init; } = "";
    public BurnIn BurnIn { get; init; } = BurnIn.None;
    public bool IncludeSubtitleFiles { get; init; } = true;

    public TimeSpan? Start { get; init; }
    public TimeSpan? End { get; init; }
    public bool KeepChapters { get; init; } = true;
    public bool KeepMetadata { get; init; } = true;
    public bool WebOptimized { get; init; } = true;
    public bool HardwareDecoding { get; init; } = true;
    public Upscaler Upscaler { get; init; } = Upscaler.Standard;
}
