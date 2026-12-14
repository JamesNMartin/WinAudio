using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WinConvert.Core;
using WinConvert.Core.Video;

namespace WinConvert.ViewModels;

public sealed record Option<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

public sealed partial class VideoSettingsViewModel : ObservableObject
{
    private IReadOnlySet<string> _working = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "libx264", "libx265", "libsvtav1", "libvpx-vp9", "prores_ks", "ffv1" };
    private bool _applying;

    public event EventHandler? Changed;

    public VideoSettingsViewModel()
    {
        Containers = VideoCatalog.Containers;
        Resolutions = VideoCatalog.Resolutions.Select(r => new Option<int>(r.Label, r.Height)).ToList();
        FrameRates = new[] { new Option<double>("Same as source", 0) }
            .Concat(VideoCatalog.FrameRates.Select(f => new Option<double>($"{f:0.###} fps", f))).ToList();
        AudioBitrates = new[] { new Option<int>("Automatic", 0) }
            .Concat(new[] { 64, 96, 128, 160, 192, 256, 320, 384, 448, 640 }.Select(b => new Option<int>($"{b} kbps", b))).ToList();
        PresetGroups = VideoPresets.All.GroupBy(p => p.Category).Select(g => new PresetGroup(g.Key, g.ToList())).ToList();
        Codecs = [];
        AudioCodecs = [];
        Encoders = [];
        Load(new VideoSettingsData());
    }

    public sealed record PresetGroup(string Name, IReadOnlyList<VideoPreset> Presets);

    public IReadOnlyList<PresetGroup> PresetGroups { get; }
    public IReadOnlyList<VideoContainer> Containers { get; }
    public IReadOnlyList<Option<int>> Resolutions { get; }
    public IReadOnlyList<Option<double>> FrameRates { get; }
    public IReadOnlyList<Option<int>> AudioBitrates { get; }

    public static IReadOnlyList<string> RateControlOptions { get; } = new[] { "Constant quality", "Average bitrate", "Target file size" };
    public static IReadOnlyList<string> DepthOptions { get; } = new[] { "Same as source", "8-bit", "10-bit" };
    public static IReadOnlyList<string> HdrOptions { get; } = new[] { "Keep HDR", "Convert to SDR" };
    public static IReadOnlyList<string> CropOptions { get; } = new[] { "None", "Remove black bars (automatic)", "Custom" };
    public static IReadOnlyList<string> TransformOptions { get; } = new[] { "None", "Rotate 90° clockwise", "Rotate 180°", "Rotate 90° counterclockwise", "Flip horizontally", "Flip vertically" };
    public static IReadOnlyList<string> FrameRateModeOptions { get; } = new[] { "Same as source", "Constant", "Peak (limit to)" };
    public static IReadOnlyList<string> DeinterlaceOptions { get; } = new[] { "Off", "Automatic (only interlaced videos)", "Always" };
    public static IReadOnlyList<string> StrengthOptions { get; } = new[] { "Off", "Light", "Medium", "Strong" };
    public static IReadOnlyList<string> TrackOptions { get; } = new[] { "None", "First track", "All tracks", "Languages…" };
    public static IReadOnlyList<string> MixdownOptions { get; } = new[] { "Keep original", "Mono", "Stereo", "5.1 surround" };
    public static IReadOnlyList<string> BurnInOptions { get; } = new[] { "Don't burn in", "Burn in forced subtitles", "Burn in the first selected track" };
    public static IReadOnlyList<string> Sections { get; } = new[] { "Video", "Picture", "Filters", "Audio", "Subtitles", "More" };

    [ObservableProperty] public partial int SectionIndex { get; set; }
    public bool ShowVideo => SectionIndex == 0;
    public bool ShowPicture => SectionIndex == 1;
    public bool ShowFilters => SectionIndex == 2;
    public bool ShowAudio => SectionIndex == 3;
    public bool ShowSubtitles => SectionIndex == 4;
    public bool ShowMore => SectionIndex == 5;

    partial void OnSectionIndexChanged(int value)
    {
        OnPropertyChanged(nameof(ShowVideo));
        OnPropertyChanged(nameof(ShowPicture));
        OnPropertyChanged(nameof(ShowFilters));
        OnPropertyChanged(nameof(ShowAudio));
        OnPropertyChanged(nameof(ShowSubtitles));
        OnPropertyChanged(nameof(ShowMore));
    }

    [ObservableProperty] public partial string PresetName { get; set; } = "Custom";

    [ObservableProperty] public partial int ContainerIndex { get; set; }
    public VideoContainer Container => Containers[Math.Clamp(ContainerIndex, 0, Containers.Count - 1)];
    public string ContainerDescription => Container.Description;
    public bool IsMp4OrMov => Container.Id is "mp4" or "mov";

    [ObservableProperty] public partial IReadOnlyList<Option<VideoCodec>> Codecs { get; set; }
    [ObservableProperty] public partial int CodecIndex { get; set; }
    public VideoCodec Codec => Codecs.ElementAtOrDefault(CodecIndex)?.Value ?? VideoCodec.H264;
    public string CodecDescription => VideoCatalog.CodecDescription(Codec);
    public bool IsEncoding => Codec != VideoCodec.Copy;
    public bool IsCopy => Codec == VideoCodec.Copy;
    public bool HasQualitySettings => IsEncoding && Codec is not (VideoCodec.ProRes or VideoCodec.Ffv1);

    [ObservableProperty] public partial IReadOnlyList<Option<EncoderPreference>> Encoders { get; set; }
    [ObservableProperty] public partial int EncoderIndex { get; set; }
    public EncoderPreference Encoder => Encoders.ElementAtOrDefault(EncoderIndex)?.Value ?? EncoderPreference.Auto;
    public VideoEncoder? ResolvedEncoder => VideoCatalog.ResolveEncoder(Codec, Encoder, _working);
    public string EncoderDescription => ResolvedEncoder is { } e
        ? (Encoder is not EncoderPreference.Auto and not EncoderPreference.Cpu && !e.IsHardware
            ? $"That GPU can't encode {VideoCatalog.CodecName(Codec)} on this PC, so {e.Name} is used."
            : $"Uses {e.Name}.")
        : IsEncoding ? "No encoder for this codec is available." : "";

    [ObservableProperty] public partial int RateControlIndex { get; set; }
    public bool IsConstantQuality => RateControlIndex == 0;
    public bool IsAverageBitrate => RateControlIndex == 1;
    public bool IsTargetSize => RateControlIndex == 2;
    [ObservableProperty] public partial double Quality { get; set; }
    public string QualityText => $"RF {Quality:0} · {VideoCatalog.QualityLabel((int)Quality)}";
    [ObservableProperty] public partial double BitrateKbps { get; set; }
    [ObservableProperty] public partial double TargetSizeMb { get; set; }
    [ObservableProperty] public partial bool TwoPass { get; set; }
    public bool TwoPassAvailable => !IsConstantQuality && ResolvedEncoder is { } e && VideoCatalog.SupportsTwoPass(e);
    [ObservableProperty] public partial double Speed { get; set; }
    public string SpeedText => VideoCatalog.SpeedName((int)Speed);
    [ObservableProperty] public partial int DepthIndex { get; set; }
    [ObservableProperty] public partial int HdrIndex { get; set; }
    [ObservableProperty] public partial int FrameRateModeIndex { get; set; }
    [ObservableProperty] public partial int FrameRateIndex { get; set; }
    public bool FrameRateEnabled => FrameRateModeIndex > 0;

    [ObservableProperty] public partial int ResolutionIndex { get; set; }
    [ObservableProperty] public partial bool AllowUpscale { get; set; }
    [ObservableProperty] public partial int UpscalerIndex { get; set; }
    public static IReadOnlyList<string> UpscalerOptions { get; } = new[] { "Standard (Lanczos)", "NVIDIA RTX Video Super Resolution (AI)" };
    public bool IsRtxUpscalerChosen => UpscalerIndex == 1;

    [ObservableProperty] public partial RtxVsrStatus VsrStatus { get; set; } = RtxVsrStatus.Checking;
    public string VsrStatusText => RtxVsr.Describe(VsrStatus);
    public bool IsVsrAvailable => VsrStatus == RtxVsrStatus.Available;
    public bool IsVsrTurnedOff => VsrStatus == RtxVsrStatus.TurnedOff;
    public bool ShowVsrSetup => IsVsrTurnedOff && IsRtxUpscalerChosen;
    public static string VsrSetupSteps => RtxVsr.SetupSteps;

    partial void OnVsrStatusChanged(RtxVsrStatus value)
    {
        OnPropertyChanged(nameof(VsrStatusText));
        OnPropertyChanged(nameof(IsVsrAvailable));
        OnPropertyChanged(nameof(IsVsrTurnedOff));
        OnPropertyChanged(nameof(ShowVsrSetup));
    }

    partial void OnUpscalerIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsRtxUpscalerChosen));
        OnPropertyChanged(nameof(ShowVsrSetup));
    }
    [ObservableProperty] public partial int CropIndex { get; set; }
    public bool IsCustomCrop => CropIndex == 2;
    [ObservableProperty] public partial double CropTop { get; set; }
    [ObservableProperty] public partial double CropBottom { get; set; }
    [ObservableProperty] public partial double CropLeft { get; set; }
    [ObservableProperty] public partial double CropRight { get; set; }
    [ObservableProperty] public partial int TransformIndex { get; set; }

    [ObservableProperty] public partial int DeinterlaceIndex { get; set; }
    [ObservableProperty] public partial int DenoiseIndex { get; set; }
    [ObservableProperty] public partial int SharpenIndex { get; set; }
    [ObservableProperty] public partial bool Deblock { get; set; }
    [ObservableProperty] public partial bool Grayscale { get; set; }

    [ObservableProperty] public partial int AudioTracksIndex { get; set; }
    public bool AudioByLanguage => AudioTracksIndex == 3;
    public bool HasAudioTracks => AudioTracksIndex > 0;
    [ObservableProperty] public partial string AudioLanguages { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<Option<AudioCodecChoice>> AudioCodecs { get; set; }
    [ObservableProperty] public partial int AudioCodecIndex { get; set; }
    [ObservableProperty] public partial int MixdownIndex { get; set; }
    [ObservableProperty] public partial int AudioBitrateIndex { get; set; }
    [ObservableProperty] public partial bool NormalizeAudio { get; set; }

    [ObservableProperty] public partial int SubtitlesIndex { get; set; }
    public bool SubtitlesByLanguage => SubtitlesIndex == 3;
    [ObservableProperty] public partial string SubtitleLanguages { get; set; } = "";
    [ObservableProperty] public partial int BurnInIndex { get; set; }
    [ObservableProperty] public partial bool IncludeSubtitleFiles { get; set; }
    public string SubtitleNote => Container.Id switch
    {
        "mp4" or "mov" => "MP4 and MOV hold text subtitles only. Picture-based ones (Blu-ray, DVD) are skipped unless you burn them in.",
        "webm" => "WebM holds text subtitles only, as WebVTT.",
        _ => "MKV keeps every subtitle as it is.",
    };

    [ObservableProperty] public partial string StartText { get; set; } = "";
    [ObservableProperty] public partial string EndText { get; set; } = "";
    public string? RangeError => ParseTime(StartText, out _) && ParseTime(EndText, out _) ? null : "Use times like 1:30 or 0:01:30.";
    public bool HasRangeError => RangeError is not null;
    [ObservableProperty] public partial bool KeepChapters { get; set; }
    [ObservableProperty] public partial bool KeepMetadata { get; set; }
    [ObservableProperty] public partial bool WebOptimized { get; set; }
    [ObservableProperty] public partial bool HardwareDecoding { get; set; }

    public string GpuSummary
    {
        get
        {
            var gpus = VideoCatalog.Encoders.Where(e => e.IsHardware && _working.Contains(e.FfmpegName))
                .GroupBy(e => e.Vendor).Select(g => $"{g.First().Name}: {string.Join(", ", g.Select(e => VideoCatalog.CodecName(e.Codec).Split(' ')[0]))}")
                .ToList();
            return gpus.Count == 0 ? "No GPU video encoder found; WinConvert uses the CPU." : "GPU encoding: " + string.Join(" · ", gpus) + ".";
        }
    }

    public void SetWorkingEncoders(IReadOnlySet<string> working)
    {
        _working = working;
        RebuildEncoders();
        OnPropertyChanged(nameof(GpuSummary));
        RaiseEncoder();
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        switch (e.PropertyName)
        {
            case nameof(ContainerIndex):
                RebuildCodecs();
                RebuildAudioCodecs();
                OnPropertyChanged(nameof(Container));
                OnPropertyChanged(nameof(ContainerDescription));
                OnPropertyChanged(nameof(IsMp4OrMov));
                OnPropertyChanged(nameof(SubtitleNote));
                break;
            case nameof(CodecIndex):
                OnPropertyChanged(nameof(Codec));
                OnPropertyChanged(nameof(CodecDescription));
                OnPropertyChanged(nameof(IsEncoding));
                OnPropertyChanged(nameof(IsCopy));
                OnPropertyChanged(nameof(HasQualitySettings));
                RebuildEncoders();
                RaiseEncoder();
                break;
            case nameof(EncoderIndex):
                OnPropertyChanged(nameof(Encoder));
                RaiseEncoder();
                break;
            case nameof(RateControlIndex):
                OnPropertyChanged(nameof(IsConstantQuality));
                OnPropertyChanged(nameof(IsAverageBitrate));
                OnPropertyChanged(nameof(IsTargetSize));
                OnPropertyChanged(nameof(TwoPassAvailable));
                break;
            case nameof(Quality): OnPropertyChanged(nameof(QualityText)); break;
            case nameof(Speed): OnPropertyChanged(nameof(SpeedText)); break;
            case nameof(FrameRateModeIndex): OnPropertyChanged(nameof(FrameRateEnabled)); break;
            case nameof(CropIndex): OnPropertyChanged(nameof(IsCustomCrop)); break;
            case nameof(AudioTracksIndex):
                OnPropertyChanged(nameof(AudioByLanguage));
                OnPropertyChanged(nameof(HasAudioTracks));
                break;
            case nameof(SubtitlesIndex): OnPropertyChanged(nameof(SubtitlesByLanguage)); break;
            case nameof(StartText) or nameof(EndText):
                OnPropertyChanged(nameof(RangeError));
                OnPropertyChanged(nameof(HasRangeError));
                break;
        }
        if (!_applying && e.PropertyName is not (nameof(SectionIndex) or nameof(PresetName)) && IsSetting(e.PropertyName))
        {
            PresetName = "Custom";
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private static bool IsSetting(string? name) => name is
        nameof(ContainerIndex) or nameof(CodecIndex) or nameof(EncoderIndex) or nameof(RateControlIndex) or nameof(Quality) or
        nameof(BitrateKbps) or nameof(TargetSizeMb) or nameof(TwoPass) or nameof(Speed) or nameof(DepthIndex) or nameof(HdrIndex) or
        nameof(FrameRateModeIndex) or nameof(FrameRateIndex) or nameof(ResolutionIndex) or nameof(AllowUpscale) or nameof(UpscalerIndex) or nameof(CropIndex) or
        nameof(CropTop) or nameof(CropBottom) or nameof(CropLeft) or nameof(CropRight) or nameof(TransformIndex) or
        nameof(DeinterlaceIndex) or nameof(DenoiseIndex) or nameof(SharpenIndex) or nameof(Deblock) or nameof(Grayscale) or
        nameof(AudioTracksIndex) or nameof(AudioLanguages) or nameof(AudioCodecIndex) or nameof(MixdownIndex) or
        nameof(AudioBitrateIndex) or nameof(NormalizeAudio) or nameof(SubtitlesIndex) or nameof(SubtitleLanguages) or
        nameof(BurnInIndex) or nameof(IncludeSubtitleFiles) or nameof(KeepChapters) or nameof(KeepMetadata) or
        nameof(WebOptimized) or nameof(HardwareDecoding) or nameof(StartText) or nameof(EndText);

    private void RaiseEncoder()
    {
        OnPropertyChanged(nameof(ResolvedEncoder));
        OnPropertyChanged(nameof(EncoderDescription));
        OnPropertyChanged(nameof(TwoPassAvailable));
    }

    private void RebuildCodecs()
    {
        var current = Codec;
        Codecs = Container.Codecs.Select(c => new Option<VideoCodec>(VideoCatalog.CodecName(c), c)).ToList();
        CodecIndex = Math.Max(0, Codecs.ToList().FindIndex(c => c.Value == current));
    }

    private void RebuildAudioCodecs()
    {
        var current = AudioCodecs.ElementAtOrDefault(AudioCodecIndex)?.Value ?? AudioCodecChoice.Auto;
        AudioCodecs = Container.AudioCodecs.Select(c => new Option<AudioCodecChoice>(VideoCatalog.AudioCodecName(c), c)).ToList();
        AudioCodecIndex = Math.Max(0, AudioCodecs.ToList().FindIndex(c => c.Value == current));
    }

    private void RebuildEncoders()
    {
        var current = Encoder;
        var list = new List<Option<EncoderPreference>> { new(VideoCatalog.VendorName(EncoderPreference.Auto), EncoderPreference.Auto) };
        list.Add(new(VideoCatalog.VendorName(EncoderPreference.Cpu), EncoderPreference.Cpu));
        foreach (var (vendor, pref) in new[] { (EncoderVendor.Nvidia, EncoderPreference.Nvidia), (EncoderVendor.Amd, EncoderPreference.Amd), (EncoderVendor.Intel, EncoderPreference.Intel) })
            if (VideoCatalog.Encoders.Any(e => e.Codec == Codec && e.Vendor == vendor && _working.Contains(e.FfmpegName)))
                list.Add(new(VideoCatalog.VendorName(pref), pref));
        var keep = _applying;
        _applying = true;
        Encoders = list;
        EncoderIndex = Math.Max(0, list.FindIndex(o => o.Value == current));
        _applying = keep;
    }

    public void ApplyPreset(VideoPreset preset)
    {
        Load(VideoSettingsData.From(preset.Options));
        PresetName = preset.Name;
    }

    public void Load(VideoSettingsData d)
    {
        _applying = true;
        try
        {
            ContainerIndex = Math.Max(0, Containers.ToList().FindIndex(c => c.Id == d.Container));
            RebuildCodecs();
            RebuildAudioCodecs();
            CodecIndex = Math.Max(0, Codecs.ToList().FindIndex(c => c.Value == d.Codec));
            RebuildEncoders();
            EncoderIndex = Math.Max(0, Encoders.ToList().FindIndex(c => c.Value == d.Encoder));
            RateControlIndex = (int)d.RateControl;
            Quality = Math.Clamp(d.Quality, 0, 51);
            BitrateKbps = d.BitrateKbps;
            TargetSizeMb = d.TargetSizeMb;
            TwoPass = d.TwoPass;
            Speed = Math.Clamp(d.Speed, 1, 5);
            DepthIndex = (int)d.Depth;
            HdrIndex = (int)d.Hdr;
            ResolutionIndex = Math.Max(0, Resolutions.ToList().FindIndex(r => r.Value == d.MaxHeight));
            AllowUpscale = d.AllowUpscale;
            UpscalerIndex = (int)d.Upscaler;
            CropIndex = (int)d.Crop;
            CropTop = d.CropTop;
            CropBottom = d.CropBottom;
            CropLeft = d.CropLeft;
            CropRight = d.CropRight;
            TransformIndex = (int)d.Transform;
            FrameRateModeIndex = (int)d.FrameRateMode;
            FrameRateIndex = Math.Max(0, FrameRates.ToList().FindIndex(f => Math.Abs(f.Value - d.FrameRate) < 0.01));
            DeinterlaceIndex = (int)d.Deinterlace;
            DenoiseIndex = (int)d.Denoise;
            SharpenIndex = (int)d.Sharpen;
            Deblock = d.Deblock;
            Grayscale = d.Grayscale;
            AudioTracksIndex = (int)d.AudioTracks;
            AudioLanguages = d.AudioLanguages;
            AudioCodecIndex = Math.Max(0, AudioCodecs.ToList().FindIndex(c => c.Value == d.AudioCodec));
            MixdownIndex = (int)d.Mixdown;
            AudioBitrateIndex = Math.Max(0, AudioBitrates.ToList().FindIndex(b => b.Value == d.AudioBitrateKbps));
            NormalizeAudio = d.NormalizeAudio;
            SubtitlesIndex = (int)d.Subtitles;
            SubtitleLanguages = d.SubtitleLanguages;
            BurnInIndex = (int)d.BurnIn;
            IncludeSubtitleFiles = d.IncludeSubtitleFiles;
            KeepChapters = d.KeepChapters;
            KeepMetadata = d.KeepMetadata;
            WebOptimized = d.WebOptimized;
            HardwareDecoding = d.HardwareDecoding;
            StartText = "";
            EndText = "";
            RaiseEncoder();
        }
        finally
        {
            _applying = false;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public VideoSettingsData ToData() => new()
    {
        Container = Container.Id,
        Codec = Codec,
        Encoder = Encoder,
        RateControl = (RateControl)Math.Clamp(RateControlIndex, 0, 2),
        Quality = (int)Math.Round(Quality),
        BitrateKbps = (int)Math.Clamp(double.IsNaN(BitrateKbps) ? 6000 : BitrateKbps, 100, 200_000),
        TargetSizeMb = Math.Clamp(double.IsNaN(TargetSizeMb) ? 100 : TargetSizeMb, 1, 100_000),
        TwoPass = TwoPass,
        Speed = (int)Math.Round(Speed),
        Depth = (ColorDepth)Math.Clamp(DepthIndex, 0, 2),
        Hdr = (HdrMode)Math.Clamp(HdrIndex, 0, 1),
        MaxHeight = Resolutions.ElementAtOrDefault(ResolutionIndex)?.Value ?? 0,
        AllowUpscale = AllowUpscale,
        Upscaler = (Upscaler)Math.Clamp(UpscalerIndex, 0, 1),
        Crop = (CropMode)Math.Clamp(CropIndex, 0, 2),
        CropTop = Px(CropTop),
        CropBottom = Px(CropBottom),
        CropLeft = Px(CropLeft),
        CropRight = Px(CropRight),
        Transform = (Transform)Math.Clamp(TransformIndex, 0, 5),
        FrameRateMode = (FrameRateMode)Math.Clamp(FrameRateModeIndex, 0, 2),
        FrameRate = FrameRates.ElementAtOrDefault(FrameRateIndex)?.Value is > 0 and var f ? f : 30,
        Deinterlace = (DeinterlaceMode)Math.Clamp(DeinterlaceIndex, 0, 2),
        Denoise = (FilterStrength)Math.Clamp(DenoiseIndex, 0, 3),
        Sharpen = (FilterStrength)Math.Clamp(SharpenIndex, 0, 3),
        Deblock = Deblock,
        Grayscale = Grayscale,
        AudioTracks = (TrackSelection)Math.Clamp(AudioTracksIndex, 0, 3),
        AudioLanguages = AudioLanguages.Trim(),
        AudioCodec = AudioCodecs.ElementAtOrDefault(AudioCodecIndex)?.Value ?? AudioCodecChoice.Auto,
        Mixdown = (Mixdown)Math.Clamp(MixdownIndex, 0, 3),
        AudioBitrateKbps = AudioBitrates.ElementAtOrDefault(AudioBitrateIndex)?.Value ?? 0,
        NormalizeAudio = NormalizeAudio,
        Subtitles = (TrackSelection)Math.Clamp(SubtitlesIndex, 0, 3),
        SubtitleLanguages = SubtitleLanguages.Trim(),
        BurnIn = (BurnIn)Math.Clamp(BurnInIndex, 0, 2),
        IncludeSubtitleFiles = IncludeSubtitleFiles,
        KeepChapters = KeepChapters,
        KeepMetadata = KeepMetadata,
        WebOptimized = WebOptimized,
        HardwareDecoding = HardwareDecoding,
    };

    private static int Px(double v) => double.IsNaN(v) ? 0 : (int)Math.Clamp(Math.Round(v), 0, 4000);

    public VideoOptions ToOptions()
    {
        ParseTime(StartText, out var start);
        ParseTime(EndText, out var end);
        return ToData().ToOptions() with { Start = start, End = end };
    }

    public static bool ParseTime(string text, out TimeSpan? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        var parts = text.Trim().Split(':');
        if (parts.Length > 3) return false;
        double seconds = 0;
        foreach (var p in parts)
        {
            if (!double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || n < 0) return false;
            seconds = seconds * 60 + n;
        }
        value = TimeSpan.FromSeconds(seconds);
        return true;
    }
}
