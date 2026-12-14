using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using WinConvert.Core;
using WinConvert.Core.Video;
using WinConvert.Services;

namespace WinConvert.ViewModels;

public sealed record Choice(string Label, int Value)
{
    public override string ToString() => Label;
}

public sealed partial class MainViewModel : ObservableObject
{
    private static readonly int[] CommonRates = [8000, 11025, 16000, 22050, 32000, 44100, 48000, 88200, 96000, 176400, 192000];

    private readonly AppSettings _settings;
    private readonly SemaphoreSlim _probeGate = new(Math.Clamp(Environment.ProcessorCount / 2, 2, 8));
    private FfmpegLocator.FfmpegPaths? _ffmpeg;
    private FfmpegCapabilities? _capabilities;
    private bool _swappingFormats;
    private CancellationTokenSource? _cts;
    private List<ConversionItem> _batch = [];
    private bool _loading;

    public MainViewModel()
    {
        _settings = SettingsStore.Load();
        _loading = true;

        Items.CollectionChanged += OnItemsChanged;
        ChannelOptions = new Choice[] { new("Keep original", 0), new("Mono", 1), new("Stereo", 2) };
        Presets = Array.Empty<QualityPreset>();
        SampleRateOptions = Array.Empty<Choice>();
        Formats = FormatCatalog.All;

        var formatIndex = Math.Max(0, Formats.ToList().FindIndex(f => f.Id == _settings.FormatId));
        SelectedFormatIndex = formatIndex;
        OnSelectedFormatIndexChanged(formatIndex);

        SelectedChannelsIndex = Math.Max(0, ChannelOptions.ToList().FindIndex(c => c.Value == _settings.Channels));
        Normalize = _settings.Normalize;
        KeepMetadata = _settings.KeepMetadata;
        KeepCoverArt = _settings.KeepCoverArt;
        SaveLocationIndex = _settings.UseCustomFolder ? 1 : 0;
        OutputFolder = _settings.OutputFolder ?? "";
        PreserveFolderStructure = _settings.PreserveFolderStructure;
        ExistingPolicyIndex = (int)_settings.ExistingFilePolicy;
        ParallelJobs = _settings.ParallelJobs > 0 ? Math.Min(_settings.ParallelJobs, MaxParallelJobs) : DefaultParallelJobs;
        NamePattern = _settings.NamePattern ?? "";
        RecycleOriginals = _settings.RecycleOriginals;
        OpenFolderWhenDone = _settings.OpenFolderWhenDone;
        ReloadPresets();
        StatusMessage = "";
        ThemeIndex = Math.Clamp(_settings.Theme, 0, 2);
        BackdropIndex = Math.Clamp(_settings.Backdrop, 0, 3);
        if (_settings.Video is { } video)
        {
            Video.Load(video);
            Video.PresetName = _settings.VideoPresetName ?? "Custom";
        }
        else
        {
            Video.ApplyPreset(VideoPresets.Default);
        }
        ModeIndex = _settings.VideoMode ? 0 : 1;
        _loading = false;

        _ = DetectFfmpegAsync();
    }

    public Func<Task<string?>>? PickFolder { get; set; }
    public Action<string, string?>? OpenFolder { get; set; }

    public ObservableCollection<ConversionItem> Items { get; } = [];
    [ObservableProperty]
    public partial IReadOnlyList<AudioFormat> Formats { get; set; }
    public IReadOnlyList<Choice> ChannelOptions { get; }

    public static int MaxParallelJobs => Math.Max(1, Environment.ProcessorCount);
    private static int DefaultParallelJobs => Math.Clamp(Environment.ProcessorCount - 1, 1, 16);
    public string CoreCountText => $"This PC has {Environment.ProcessorCount} logical processors.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedFormat), nameof(FormatDescription), nameof(ChannelsEnabled), nameof(CoverArtSupported), nameof(FormatHint))]
    public partial int SelectedFormatIndex { get; set; }

    public AudioFormat SelectedFormat => Formats[Math.Clamp(SelectedFormatIndex, 0, Formats.Count - 1)];
    public string FormatDescription => $"{SelectedFormat.Category} · {SelectedFormat.Description}";
    public bool ChannelsEnabled => SelectedFormat.FixedChannels is null;
    public bool CoverArtSupported => SelectedFormat.SupportsCoverArt;

    public string FormatHint
    {
        get
        {
            var f = SelectedFormat;
            var parts = new List<string>();
            if (f.FixedChannels == 1) parts.Add("Output is mono");
            else if (f.FixedChannels == 2) parts.Add("Output is stereo");
            else if (f.MaxChannels < 8) parts.Add($"Up to {f.MaxChannels} channels; more are downmixed");
            if (f.SampleRates is { Count: 1 } one) parts.Add($"always {one[0] / 1000.0:0.###} kHz");
            if (f.Experimental) parts.Add("uses FFmpeg's experimental encoder");
            return parts.Count == 0 ? "" : string.Join("; ", parts) + ".";
        }
    }

    [ObservableProperty]
    public partial IReadOnlyList<QualityPreset> Presets { get; set; }

    [ObservableProperty]
    public partial int SelectedPresetIndex { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<Choice> SampleRateOptions { get; set; }

    [ObservableProperty]
    public partial int SelectedSampleRateIndex { get; set; }

    [ObservableProperty]
    public partial int SelectedChannelsIndex { get; set; }

    partial void OnSelectedFormatIndexChanged(int value)
    {
        if (value < 0 || _swappingFormats) return;
        var f = SelectedFormat;
        var previousRate = SampleRateOptions.ElementAtOrDefault(SelectedSampleRateIndex)?.Value ?? _settings.SampleRate;

        Presets = f.Presets.Where(pr => _capabilities?.Supports(f, pr) ?? true).ToList();
        var wanted = _settings.PresetByFormat.TryGetValue(f.Id, out var p) && p >= 0 && p < f.Presets.Count ? p : f.DefaultPreset;
        SelectedPresetIndex = Math.Max(0, Presets.ToList().IndexOf(f.Presets[wanted]));

        var rates = f.SampleRates ?? CommonRates;
        var options = new List<Choice>();
        if (f.SampleRates is not { Count: 1 })
            options.Add(new("Keep original", 0));
        options.AddRange(rates.Select(r => new Choice($"{r / 1000.0:0.###} kHz", r)));
        SampleRateOptions = options;
        SelectedSampleRateIndex = Math.Max(0, options.FindIndex(o => o.Value == previousRate));

        if (!_loading) _settings.FormatId = f.Id;
        RaiseQualityAdvice();
    }

    partial void OnSelectedPresetIndexChanged(int value)
    {
        if (!_loading && !_swappingFormats && CatalogPresetIndex is int i) _settings.PresetByFormat[SelectedFormat.Id] = i;
        RaiseQualityAdvice();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasQualityAdvice))]
    public partial string? QualityAdvice { get; set; }

    public bool HasQualityAdvice => QualityAdvice is not null;

    public VideoSettingsViewModel Video { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVideoMode), nameof(IsAudioMode), nameof(ConvertButtonText))]
    public partial int ModeIndex { get; set; }

    public bool IsVideoMode => ModeIndex == 0;
    public bool IsAudioMode => ModeIndex != 0;

    partial void OnModeIndexChanged(int value)
    {
        if (value < 0) return;
        RaiseFlow();
        RaiseQualityAdvice();
        if (!_loading) SaveSettings();
    }

    private void RaiseQualityAdvice()
    {
        if (Formats is null || Presets is null) return;
        if (IsVideoMode)
        {
            foreach (var item in Items) item.QualityWarning = null;
            QualityAdvice = null;
            return;
        }
        var format = SelectedFormat;
        var preset = CatalogPresetIndex ?? format.DefaultPreset;
        var videosAsVideo = HasMixedQueue && MixedVideoIndex == 0;
        var checkedItems = Items.Where(i => i.Info is { HasAudio: true } && i.State != ItemState.Done && !(videosAsVideo && IsVideoItem(i))).ToList();
        var toCheck = checkedItems.ToHashSet();
        foreach (var item in Items)
            item.QualityWarning = toCheck.Contains(item) ? QualityAdvisor.CheckFile(item.Info!, format, preset) : null;

        var advice = QualityAdvisor.Advise(checkedItems.Select(i => i.Info!), format, preset);
        if (advice is not null && checkedItems.Count > 1)
        {
            var marked = checkedItems.Count(i => i.HasQualityWarning);
            advice += marked == 1 ? " It's marked in the list." : " They're marked in the list.";
        }
        QualityAdvice = advice;
    }

    private int? CatalogPresetIndex
    {
        get
        {
            var preset = Presets.ElementAtOrDefault(SelectedPresetIndex);
            return preset is null ? null : SelectedFormat.Presets.ToList().IndexOf(preset);
        }
    }

    [ObservableProperty]
    public partial bool Normalize { get; set; }

    [ObservableProperty]
    public partial bool KeepMetadata { get; set; }

    [ObservableProperty]
    public partial bool KeepCoverArt { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UseCustomFolder))]
    public partial int SaveLocationIndex { get; set; }

    public bool UseCustomFolder => SaveLocationIndex == 1;

    [ObservableProperty]
    public partial string OutputFolder { get; set; } = "";

    [ObservableProperty]
    public partial bool PreserveFolderStructure { get; set; }

    [ObservableProperty]
    public partial int ExistingPolicyIndex { get; set; }

    [ObservableProperty]
    public partial double ParallelJobs { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NamePatternError), nameof(HasNamePatternError), nameof(CanStart))]
    public partial string NamePattern { get; set; } = "";

    public string? NamePatternError => WinConvert.Core.NamePattern.Validate(NamePattern);
    public bool HasNamePatternError => NamePatternError is not null;
    public static string NamePatternHelp { get; } =
        "Leave empty to keep each file's name, or build names from tags:\n\n" +
        string.Join("\n", WinConvert.Core.NamePattern.Tokens.Select(t => $"{t.Token}   {t.Description}")) +
        "\n\nUse \\ to make folders, as in {artist}\\{album}\\{track:00} {title}. " +
        "A file missing a tag the pattern uses keeps its original name.";

    [ObservableProperty]
    public partial bool RecycleOriginals { get; set; }

    [ObservableProperty]
    public partial bool OpenFolderWhenDone { get; set; }

    public ObservableCollection<SavedPreset> SavedPresets { get; } = [];
    private readonly PresetStore _presetStore = new();

    public void ReloadPresets()
    {
        SavedPresets.Clear();
        foreach (var p in _presetStore.Load()) SavedPresets.Add(p);
    }

    public bool PresetExists(string name) =>
        SavedPresets.Any(p => string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    public void SaveCurrentAsPreset(string name)
    {
        try
        {
            if (IsVideoMode)
            {
                _presetStore.Upsert(new SavedPreset
                {
                    Name = name.Trim(),
                    Video = Video.ToData(),
                    NamePattern = string.IsNullOrWhiteSpace(NamePattern) ? null : NamePattern.Trim(),
                });
                Video.PresetName = name.Trim();
                ReloadPresets();
                StatusMessage = $"Saved preset \"{name.Trim()}\".";
                return;
            }
            _presetStore.Upsert(new SavedPreset
            {
                Name = name.Trim(),
                FormatId = SelectedFormat.Id,
                Quality = CatalogPresetIndex ?? SelectedFormat.DefaultPreset,
                SampleRate = SampleRateOptions.ElementAtOrDefault(SelectedSampleRateIndex)?.Value ?? 0,
                Channels = ChannelOptions.ElementAtOrDefault(SelectedChannelsIndex)?.Value ?? 0,
                Normalize = Normalize,
                KeepMetadata = KeepMetadata,
                KeepCoverArt = KeepCoverArt,
                NamePattern = string.IsNullOrWhiteSpace(NamePattern) ? null : NamePattern.Trim(),
            });
            ReloadPresets();
            StatusMessage = $"Saved preset \"{name.Trim()}\".";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = $"Couldn't save the preset: {ex.Message}";
        }
    }

    public void DeletePreset(SavedPreset preset)
    {
        try
        {
            _presetStore.Delete(preset.Name);
            ReloadPresets();
            StatusMessage = $"Deleted preset \"{preset.Name}\".";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = $"Couldn't delete the preset: {ex.Message}";
        }
    }

    public void ApplyVideoPreset(VideoPreset preset)
    {
        ModeIndex = 0;
        Video.ApplyPreset(preset);
        StatusMessage = $"Using preset \"{preset.Name}\": {preset.Description}";
    }

    public void ApplyPreset(SavedPreset preset)
    {
        if (preset.Video is { } video)
        {
            ModeIndex = 0;
            Video.Load(video);
            Video.PresetName = preset.Name;
            NamePattern = preset.NamePattern ?? "";
            StatusMessage = $"Using preset \"{preset.Name}\".";
            return;
        }
        ModeIndex = 1;
        var index = Formats.ToList().FindIndex(f => f.Id == preset.FormatId);
        if (index < 0)
        {
            StatusMessage = $"The preset \"{preset.Name}\" uses a format this copy of WinConvert can't produce.";
            return;
        }
        if (preset.Quality >= 0) _settings.PresetByFormat[preset.FormatId] = preset.Quality;
        if (SelectedFormatIndex == index) OnSelectedFormatIndexChanged(index);
        else SelectedFormatIndex = index;
        var rate = SampleRateOptions.ToList().FindIndex(o => o.Value == preset.SampleRate);
        SelectedSampleRateIndex = rate >= 0 ? rate : 0;
        SelectedChannelsIndex = Math.Max(0, ChannelOptions.ToList().FindIndex(c => c.Value == preset.Channels));
        Normalize = preset.Normalize;
        KeepMetadata = preset.KeepMetadata;
        KeepCoverArt = preset.KeepCoverArt;
        NamePattern = preset.NamePattern ?? "";
        StatusMessage = $"Using preset \"{preset.Name}\".";
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(CanStart), nameof(ConvertButtonText), nameof(CanEditQueue), nameof(IsNextStep), nameof(IsConvertStep))]
    public partial bool IsBusy { get; set; }

    public bool IsIdle => !IsBusy;
    public bool CanEditQueue => !IsBusy && HasItems;

    [ObservableProperty]
    public partial double OverallProgress { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    public partial bool FfmpegMissing { get; set; }

    [ObservableProperty]
    public partial string EngineDescription { get; set; } = "";

    public string AppVersion =>
        $"WinConvert {typeof(MainViewModel).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion.Split('+')[0] ?? "1.0"}";

    [ObservableProperty]
    public partial int ThemeIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSolidBackground))]
    public partial int BackdropIndex { get; set; }

    public bool IsSolidBackground => BackdropIndex == 3;

    partial void OnThemeIndexChanged(int value)
    {
        if (_loading || value < 0) return;
        _settings.Theme = value;
        SettingsStore.Save(_settings);
    }

    partial void OnBackdropIndexChanged(int value)
    {
        if (_loading || value < 0) return;
        _settings.Backdrop = value;
        SettingsStore.Save(_settings);
    }

    public bool HasItems => Items.Count > 0;
    public bool IsEmpty => Items.Count == 0;

    private IEnumerable<ConversionItem> PendingItems =>
        Items.Where(i => i.State is ItemState.Reading or ItemState.Ready or ItemState.Failed or ItemState.Canceled or ItemState.Skipped
                         && (i.State == ItemState.Reading || i.CanConvert));

    public bool CanStart => !IsBusy && !FfmpegMissing && !HasNamePatternError && Items.Any(i => i.CanConvert || i.State == ItemState.Reading);

    private static bool IsVideoItem(ConversionItem i) =>
        i.Info?.HasVideo ?? SupportedInputs.VideoExtensions.Contains(Path.GetExtension(i.SourcePath), StringComparer.OrdinalIgnoreCase);

    private IEnumerable<ConversionItem> ConvertibleItems => Items.Where(i => i.State != ItemState.Unsupported);
    public int VideoFileCount => ConvertibleItems.Count(IsVideoItem);
    public int AudioFileCount => ConvertibleItems.Count(i => !IsVideoItem(i));
    public bool HasMixedQueue => VideoFileCount > 0 && AudioFileCount > 0;
    public bool IsNextStep => IsVideoMode && !IsBusy && AudioFileCount > 0;
    public bool IsConvertStep => !IsNextStep;

    [ObservableProperty]
    public partial int MixedVideoIndex { get; set; }

    partial void OnMixedVideoIndexChanged(int value) => RaiseQualityAdvice();

    public bool ShowMixedChoice => IsAudioMode && HasMixedQueue;
    public string MixedQueueText =>
        $"Your list has {VideoFileCount} video{(VideoFileCount == 1 ? "" : "s")} and {AudioFileCount} audio file{(AudioFileCount == 1 ? "" : "s")}. " +
        "These settings are for the audio files. For the videos:";

    public string ConvertButtonText
    {
        get
        {
            if (IsBusy) return "Converting…";
            if (IsNextStep) return "Next: audio settings";
            var pending = PendingItems.Count();
            if (pending > 0) return pending == 1 ? "Convert 1 file" : $"Convert {pending} files";
            var done = Items.Count(i => i.CanConvert);
            return done > 0 ? (done == 1 ? "Convert again" : $"Convert all {done} again") : "Convert";
        }
    }

    public string QueueSummary
    {
        get
        {
            if (Items.Count == 0) return "";
            var size = Items.Sum(i => i.SourceSize);
            return $"{Items.Count} file{(Items.Count == 1 ? "" : "s")} · {ConversionItem.FormatSize(size)}";
        }
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
            foreach (ConversionItem i in e.NewItems) i.PropertyChanged += OnItemPropertyChanged;
        if (e.OldItems is not null)
            foreach (ConversionItem i in e.OldItems) i.PropertyChanged -= OnItemPropertyChanged;
        RaiseQueueChanged();
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ConversionItem.State)) RaiseQueueChanged();
    }

    private void RaiseQueueChanged()
    {
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanEditQueue));
        OnPropertyChanged(nameof(ConvertButtonText));
        OnPropertyChanged(nameof(QueueSummary));
        RaiseFlow();
        RaiseQualityAdvice();
    }

    private void RaiseFlow()
    {
        OnPropertyChanged(nameof(VideoFileCount));
        OnPropertyChanged(nameof(AudioFileCount));
        OnPropertyChanged(nameof(HasMixedQueue));
        OnPropertyChanged(nameof(IsNextStep));
        OnPropertyChanged(nameof(IsConvertStep));
        OnPropertyChanged(nameof(ConvertButtonText));
        OnPropertyChanged(nameof(ShowMixedChoice));
        OnPropertyChanged(nameof(MixedQueueText));
    }

    public async Task DetectFfmpegAsync()
    {
        var found = FfmpegLocator.FindBuiltIn();
        FfmpegCapabilities? caps = null;
        if (found is not null)
        {
            try { caps = await Task.Run(() => FfmpegCapabilities.ReadAsync(found.Ffmpeg)); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { found = null; }
        }

        _ffmpeg = found;
        _capabilities = caps;
        FfmpegMissing = found is null;
        if (found is null)
        {
            EngineDescription = "The built-in audio engine is missing.";
            return;
        }

        ApplyFormatList(FormatCatalog.All.Where(f => caps!.Supports(f)).ToList());
        _ = DetectEncodersAsync(found, caps!);
        EngineDescription = $"Audio engine: FFmpeg {caps!.Version}, built in.";

        foreach (var item in Items.Where(i => i.Info is null && i.State is ItemState.Reading or ItemState.Unsupported))
            item.ProbeTask = ProbeAsync(item);
    }

    private void ApplyFormatList(IReadOnlyList<AudioFormat> formats)
    {
        if (formats.Count == 0) formats = FormatCatalog.All;
        var currentId = _settings.FormatId;
        _swappingFormats = true;
        try
        {
            Formats = formats;
            SelectedFormatIndex = Math.Max(0, formats.ToList().FindIndex(f => f.Id == currentId));
        }
        finally
        {
            _swappingFormats = false;
        }
        OnSelectedFormatIndexChanged(SelectedFormatIndex);
        OnPropertyChanged(nameof(SelectedFormat));
        OnPropertyChanged(nameof(FormatDescription));
        OnPropertyChanged(nameof(FormatHint));
        OnPropertyChanged(nameof(ChannelsEnabled));
        OnPropertyChanged(nameof(CoverArtSupported));
    }

    public async Task AddPathsAsync(IEnumerable<string> paths)
    {
        var list = paths.ToList();
        if (list.Count == 0) return;
        var expanded = await Task.Run(() => SupportedInputs.Expand(list).ToList());
        var existing = new HashSet<string>(Items.Select(i => i.SourcePath), StringComparer.OrdinalIgnoreCase);
        var added = 0;
        foreach (var (file, root) in expanded)
        {
            if (!existing.Add(file)) continue;
            var item = new ConversionItem(file, root);
            try { item.SourceSize = new FileInfo(file).Length; } catch (IOException) { }
            Items.Add(item);
            item.ProbeTask = ProbeAsync(item);
            added++;
        }
        if (added > 0 && HasMixedQueue && !IsBusy) ModeIndex = 0;
        StatusMessage = added switch
        {
            0 when expanded.Count == 0 => "No audio or video files found there.",
            0 => "Those files are already in the list.",
            _ => $"Added {added} file{(added == 1 ? "" : "s")}.",
        };
        RaiseQueueChanged();
    }

    private async Task ProbeAsync(ConversionItem item)
    {
        if (_ffmpeg is not { } ff)
        {
            item.Details = "Waiting for FFmpeg…";
            return;
        }
        item.State = ItemState.Reading;
        await _probeGate.WaitAsync();
        try
        {
            var info = await Task.Run(() => new MediaProber(ff.Ffprobe).ProbeAsync(item.SourcePath));
            item.Info = info;
            item.Details = $"{(info.HasVideo ? info.VideoSummary : info.Summary)} · {ConversionItem.FormatSize(item.SourceSize)}";
            item.State = info.HasAudio || info.HasVideo ? ItemState.Ready : ItemState.Unsupported;
            if (!info.HasAudio && !info.HasVideo) item.Error = "This file has no audio or video track.";
        }
        catch (Exception ex)
        {
            item.Details = ConversionItem.FormatSize(item.SourceSize);
            item.Error = $"Not a readable audio or video file ({ex.Message.TrimEnd('.')})." ;
            item.State = ItemState.Unsupported;
        }
        finally
        {
            _probeGate.Release();
        }
    }

    public void Remove(ConversionItem item)
    {
        if (item.CanRemove) Items.Remove(item);
    }

    public void ClearAll()
    {
        if (IsBusy) return;
        Items.Clear();
        StatusMessage = "";
        OverallProgress = 0;
    }

    public void ClearFinished()
    {
        foreach (var i in Items.Where(i => i.State is ItemState.Done or ItemState.Skipped or ItemState.Unsupported).ToList())
            Items.Remove(i);
    }

    public void Cancel()
    {
        _cts?.Cancel();
        StatusMessage = "Canceling…";
    }

    public async Task ConvertAsync()
    {
        if (IsBusy || _ffmpeg is not { } ff) return;

        if (IsNextStep)
        {
            var n = AudioFileCount;
            ModeIndex = 1;
            StatusMessage = $"Now choose settings for the {n} audio file{(n == 1 ? "" : "s")}, then press Convert.";
            return;
        }

        if (UseCustomFolder && string.IsNullOrWhiteSpace(OutputFolder))
        {
            var picked = PickFolder is null ? null : await PickFolder();
            if (string.IsNullOrWhiteSpace(picked))
            {
                StatusMessage = "Choose a folder to save the converted files in.";
                return;
            }
            OutputFolder = picked;
        }

        var batch = PendingItems.ToList();
        if (batch.Count == 0) batch = Items.Where(i => i.CanConvert).ToList();
        if (batch.Count == 0) return;

        var videosAsVideo = IsVideoMode || (HasMixedQueue && MixedVideoIndex == 0);
        var videoItems = videosAsVideo ? batch.Where(IsVideoItem).ToList() : [];
        var audioItems = batch.Except(videoItems).ToList();

        VideoOptions? videoOptions = null;
        VideoEncoder? encoder = null;
        if (videoItems.Count > 0)
        {
            if (Video.HasRangeError)
            {
                StatusMessage = "Fix the start or end time under Video ▸ More first.";
                return;
            }
            videoOptions = Video.ToOptions();
            if (videoOptions.Upscaler == Upscaler.RtxVsr && !Video.IsVsrAvailable)
                videoOptions = videoOptions with { Upscaler = Upscaler.Standard };
            encoder = Video.ResolvedEncoder;
            if (videoOptions.Codec != VideoCodec.Copy && encoder is null)
            {
                StatusMessage = $"No {VideoCatalog.CodecName(videoOptions.Codec)} encoder is available.";
                return;
            }
        }

        SaveSettings();
        var audioOptions = new ConversionOptions
        {
            Format = SelectedFormat,
            PresetIndex = CatalogPresetIndex ?? -1,
            SampleRate = SampleRateOptions.ElementAtOrDefault(SelectedSampleRateIndex)?.Value ?? 0,
            Channels = ChannelsEnabled ? ChannelOptions.ElementAtOrDefault(SelectedChannelsIndex)?.Value ?? 0 : 0,
            Normalize = Normalize,
            KeepMetadata = KeepMetadata,
            KeepCoverArt = KeepCoverArt,
        };
        var outputSettings = new OutputSettings(
            UseCustomFolder ? OutputFolder : null, PreserveFolderStructure, (ExistingFilePolicy)Math.Max(0, ExistingPolicyIndex),
            string.IsNullOrWhiteSpace(NamePattern) ? null : NamePattern.Trim());
        var recycle = RecycleOriginals;

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _batch = batch;
        foreach (var item in batch) item.ResetForRun();
        IsBusy = true;
        OverallProgress = 0;

        var parts = new List<string>();
        if (videoItems.Count > 0)
        {
            var how = videoOptions!.Codec == VideoCodec.Copy ? "without re-encoding" : $"with {encoder!.Name}";
            parts.Add($"{videoItems.Count} video{(videoItems.Count == 1 ? "" : "s")} to {videoOptions.Container.Name} {how}");
        }
        if (audioItems.Count > 0)
            parts.Add($"{audioItems.Count} file{(audioItems.Count == 1 ? "" : "s")} to {SelectedFormat.Name}");
        StatusMessage = $"Converting {string.Join(" and ", parts)}…";

        var stopwatch = Stopwatch.StartNew();
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var running = new List<Task>();
        var audioConverter = new AudioConverter(ff.Ffmpeg);
        var videoConverter = new VideoConverter(ff.Ffmpeg);
        var audioGate = new SemaphoreSlim(Math.Clamp((int)ParallelJobs, 1, MaxParallelJobs));
        var videoGate = new SemaphoreSlim(videoOptions is null ? 1 : videoOptions.Codec == VideoCodec.Copy ? 4 : encoder!.IsHardware ? 2 : 1);

        async Task LaunchAsync(List<ConversionItem> items, SemaphoreSlim gate, Func<ConversionItem, Task> start)
        {
            try
            {
                foreach (var item in items)
                {
                    await gate.WaitAsync(ct);
                    running.Add(start(item));
                }
            }
            catch (OperationCanceledException) { }
        }

        await Task.WhenAll(
            LaunchAsync(videoItems, videoGate, item => RunOneVideoAsync(item, videoConverter, videoOptions!, encoder, outputSettings, recycle, reserved, videoGate, ct)),
            LaunchAsync(audioItems, audioGate, item => RunOneAsync(item, audioConverter, audioOptions, outputSettings, recycle, reserved, audioGate, ct)));
        await Task.WhenAll(running);
        foreach (var item in batch.Where(i => i.State == ItemState.Queued)) item.State = ItemState.Canceled;

        stopwatch.Stop();
        IsBusy = false;
        _cts.Dispose();
        _cts = null;
        UpdateOverallProgress();
        StatusMessage = Summarize(batch, stopwatch.Elapsed);

        if (OpenFolderWhenDone && batch.FirstOrDefault(i => i.State == ItemState.Done) is { OutputPath: { } first })
        {
            var folder = UseCustomFolder && Directory.Exists(OutputFolder) ? OutputFolder : Path.GetDirectoryName(first)!;
            OpenFolder?.Invoke(folder, UseCustomFolder ? null : first);
        }
    }

    private async Task RunOneAsync(
        ConversionItem item, AudioConverter converter, ConversionOptions options, OutputSettings outputSettings,
        bool recycleOriginal, HashSet<string> reserved, SemaphoreSlim gate, CancellationToken ct)
    {
        try
        {
            if (item.ProbeTask is { } probe) await probe;
            ct.ThrowIfCancellationRequested();
            if (item.Info is not { HasAudio: true } info)
            {
                item.State = ItemState.Unsupported;
                return;
            }

            var output = OutputPlanner.Plan(item.SourcePath, item.SourceRoot, options.Format, outputSettings, reserved, info);
            if (output is null)
            {
                item.Error = null;
                item.Details = $"Skipped: {Path.GetFileName(OutputPlanner.TargetPath(item.SourcePath, item.SourceRoot, options.Format, outputSettings, info))} already exists";
                item.State = ItemState.Skipped;
                return;
            }

            item.State = ItemState.Converting;
            var progress = new Progress<double>(p =>
            {
                item.Progress = p * 100;
                UpdateOverallProgress();
            });
            await converter.ConvertAsync(item.SourcePath, output, info, options, progress, ct);

            item.OutputPath = output;
            long size = 0;
            try { size = new FileInfo(output).Length; } catch (IOException) { }
            item.Details = $"Saved as {Path.GetFileName(output)} · {ConversionItem.FormatSize(size)}";
            if (recycleOriginal)
            {
                try
                {
                    var source = item.SourcePath;
                    await Task.Run(() => Originals.MoveToRecycleBin(source));
                    item.Details += " · original moved to the Recycle Bin";
                }
                catch (IOException ex)
                {
                    item.Error = ex.Message;
                }
            }
            item.State = ItemState.Done;
        }
        catch (OperationCanceledException)
        {
            item.State = ItemState.Canceled;
        }
        catch (Exception ex)
        {
            item.Error = ex.Message;
            item.State = ItemState.Failed;
        }
        finally
        {
            gate.Release();
            UpdateOverallProgress();
        }
    }

    private bool _hasNvidiaGpu;

    public async Task CheckRtxVsrAsync()
    {
        if (_ffmpeg is not { } ff) return;
        Video.VsrStatus = RtxVsrStatus.Checking;
        Video.VsrStatus = await Task.Run(() => RtxVsr.CheckAsync(ff.Ffmpeg, _hasNvidiaGpu));
    }

    private async Task DetectEncodersAsync(FfmpegLocator.FfmpegPaths ff, FfmpegCapabilities caps)
    {
        try
        {
            var working = await Task.Run(() => EncoderProbe.DetectAsync(ff.Ffmpeg, caps));
            Video.SetWorkingEncoders(working);
            EngineDescription = $"Audio and video engine: FFmpeg {caps.Version}, built in. {Video.GpuSummary}";
            _hasNvidiaGpu = working.Contains("h264_nvenc");
            await CheckRtxVsrAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    private async Task RunOneVideoAsync(
        ConversionItem item, VideoConverter converter, VideoOptions options, VideoEncoder? encoder, OutputSettings outputSettings,
        bool recycleOriginal, HashSet<string> reserved, SemaphoreSlim gate, CancellationToken ct)
    {
        try
        {
            if (item.ProbeTask is { } probe) await probe;
            ct.ThrowIfCancellationRequested();
            if (item.Info is not { } info || !info.HasVideo)
            {
                item.Details = "Audio only · switch to Audio to convert this file";
                item.State = ItemState.Skipped;
                return;
            }

            var output = OutputPlanner.Plan(item.SourcePath, item.SourceRoot, options.Container.Extension, outputSettings, reserved, info);
            if (output is null)
            {
                item.Details = $"Skipped: {Path.GetFileName(OutputPlanner.TargetPath(item.SourcePath, item.SourceRoot, options.Container.Extension, outputSettings, info))} already exists";
                item.State = ItemState.Skipped;
                return;
            }

            item.State = ItemState.Converting;
            var progress = new Progress<double>(p =>
            {
                item.Progress = p * 100;
                UpdateOverallProgress();
            });
            var note = await converter.ConvertAsync(item.SourcePath, output, info, options, encoder, progress, ct);

            item.OutputPath = output;
            long size = 0;
            try { size = new FileInfo(output).Length; } catch (IOException) { }
            item.Details = $"Saved as {Path.GetFileName(output)} · {ConversionItem.FormatSize(size)}";
            if (note is not null) item.Error = note;
            if (recycleOriginal)
            {
                try
                {
                    var source = item.SourcePath;
                    await Task.Run(() => Originals.MoveToRecycleBin(source));
                    item.Details += " · original moved to the Recycle Bin";
                }
                catch (IOException ex)
                {
                    item.Error = ex.Message;
                }
            }
            item.State = ItemState.Done;
        }
        catch (OperationCanceledException)
        {
            item.State = ItemState.Canceled;
        }
        catch (Exception ex)
        {
            item.Error = ex.Message;
            item.State = ItemState.Failed;
        }
        finally
        {
            gate.Release();
            UpdateOverallProgress();
        }
    }

    public async Task<string> RenderPreviewAsync(ConversionItem item, double fraction, CancellationToken ct)
    {
        if (_ffmpeg is not { } ff || item.Info is not { HasVideo: true } info) throw new InvalidOperationException("This file has no video to preview.");
        var options = Video.ToOptions();
        if (options.Upscaler == Upscaler.RtxVsr && !Video.IsVsrAvailable) options = options with { Upscaler = Upscaler.Standard };
        var seconds = (info.Duration?.TotalSeconds ?? 0) * Math.Clamp(fraction, 0, 0.98);
        var png = Path.Combine(Path.GetTempPath(), "WinConvert", "preview", $"{Guid.NewGuid():N}.png");
        Directory.CreateDirectory(Path.GetDirectoryName(png)!);
        await new VideoConverter(ff.Ffmpeg).RenderPreviewAsync(item.SourcePath, info, options, Video.ResolvedEncoder, seconds, png, ct);
        return png;
    }

    public string PreviewDescription(ConversionItem item)
    {
        if (item.Info?.Video is not { } v) return "";
        var o = Video.ToOptions();
        if (o.Codec == VideoCodec.Copy) return $"Kept as is: {v.DisplayWidth}×{v.DisplayHeight}";
        var g = VideoCommandBuilder.ComputeGeometry(v, o, o.Crop == CropMode.Custom ? o.CustomCrop : CropRect.Zero);
        var crop = o.Crop == CropMode.Auto ? " (before removing black bars)" : "";
        return $"{v.DisplayWidth}×{v.DisplayHeight} → {g.OutputWidth}×{g.OutputHeight}{crop}";
    }

    private void UpdateOverallProgress()
    {
        if (_batch.Count == 0) return;
        double total = 0;
        foreach (var i in _batch)
            total += i.State is ItemState.Converting or ItemState.Queued ? i.Progress : 100;
        OverallProgress = total / _batch.Count;
    }

    private static string Summarize(List<ConversionItem> batch, TimeSpan elapsed)
    {
        int Count(ItemState s) => batch.Count(i => i.State == s);
        var done = Count(ItemState.Done);
        var parts = new List<string> { $"Converted {done} of {batch.Count} file{(batch.Count == 1 ? "" : "s")} in {FormatElapsed(elapsed)}" };
        if (Count(ItemState.Failed) is var failed and > 0) parts.Add($"{failed} failed");
        if (Count(ItemState.Skipped) is var skipped and > 0) parts.Add($"{skipped} skipped");
        if (Count(ItemState.Canceled) is var canceled and > 0) parts.Add($"{canceled} canceled");
        return string.Join(" · ", parts) + ".";
    }

    private static string FormatElapsed(TimeSpan t) =>
        t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes}m {t.Seconds}s" : $"{t.TotalSeconds:0.0}s";

    public void SaveSettings()
    {
        _settings.FormatId = SelectedFormat.Id;
        if (CatalogPresetIndex is int presetIndex) _settings.PresetByFormat[SelectedFormat.Id] = presetIndex;
        _settings.SampleRate = SampleRateOptions.ElementAtOrDefault(SelectedSampleRateIndex)?.Value ?? 0;
        _settings.Channels = ChannelOptions.ElementAtOrDefault(SelectedChannelsIndex)?.Value ?? 0;
        _settings.Normalize = Normalize;
        _settings.KeepMetadata = KeepMetadata;
        _settings.KeepCoverArt = KeepCoverArt;
        _settings.UseCustomFolder = UseCustomFolder;
        _settings.OutputFolder = string.IsNullOrWhiteSpace(OutputFolder) ? null : OutputFolder;
        _settings.PreserveFolderStructure = PreserveFolderStructure;
        _settings.ExistingFilePolicy = (ExistingFilePolicy)Math.Max(0, ExistingPolicyIndex);
        _settings.ParallelJobs = (int)ParallelJobs;
        _settings.NamePattern = string.IsNullOrWhiteSpace(NamePattern) ? null : NamePattern.Trim();
        _settings.RecycleOriginals = RecycleOriginals;
        _settings.OpenFolderWhenDone = OpenFolderWhenDone;
        _settings.VideoMode = IsVideoMode;
        _settings.Video = Video.ToData();
        _settings.VideoPresetName = Video.PresetName;
        SettingsStore.Save(_settings);
    }
}
