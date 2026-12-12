using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using WinAudio.Core;
using WinAudio.Services;

namespace WinAudio.ViewModels;

public sealed record Choice(string Label, int Value)
{
    public override string ToString() => Label;
}

/// <summary>State and logic behind the main window. All members run on the UI thread.</summary>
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
        StatusMessage = "";
        ThemeIndex = Math.Clamp(_settings.Theme, 0, 2);
        BackdropIndex = Math.Clamp(_settings.Backdrop, 0, 3);
        _loading = false;

        _ = DetectFfmpegAsync();
    }

    /// <summary>Set by the window: shows a folder picker and returns the chosen path.</summary>
    public Func<Task<string?>>? PickFolder { get; set; }

    public ObservableCollection<ConversionItem> Items { get; } = [];
    /// <summary>The formats the current FFmpeg can produce (all of them until it has been checked).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AudioFormat> Formats { get; set; }
    public IReadOnlyList<Choice> ChannelOptions { get; }

    // One encode is mostly single-threaded, so run about one per core.
    public static int MaxParallelJobs => Math.Max(1, Environment.ProcessorCount);
    private static int DefaultParallelJobs => Math.Clamp(Environment.ProcessorCount - 1, 1, 16);
    public string CoreCountText => $"This PC has {Environment.ProcessorCount} logical processors.";

    // ---------------- Format and quality ----------------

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
        // The ComboBox reports -1 while its list is being replaced; keep the current settings.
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
    }

    partial void OnSelectedPresetIndexChanged(int value)
    {
        if (!_loading && !_swappingFormats && CatalogPresetIndex is int i) _settings.PresetByFormat[SelectedFormat.Id] = i;
    }

    /// <summary>The selected preset's index in the format's full preset list.</summary>
    private int? CatalogPresetIndex
    {
        get
        {
            var preset = Presets.ElementAtOrDefault(SelectedPresetIndex);
            return preset is null ? null : SelectedFormat.Presets.ToList().IndexOf(preset);
        }
    }

    // ---------------- Options ----------------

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

    // ---------------- Status ----------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(CanStart), nameof(ConvertButtonText), nameof(CanEditQueue))]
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

    /// <summary>Which FFmpeg is in use, for the About section of Settings.</summary>
    [ObservableProperty]
    public partial string EngineDescription { get; set; } = "";

    public string AppVersion =>
        $"WinAudio {typeof(MainViewModel).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion.Split('+')[0] ?? "1.0"}";

    // ---------------- Appearance ----------------

    /// <summary>0 = follow Windows, 1 = light, 2 = dark.</summary>
    [ObservableProperty]
    public partial int ThemeIndex { get; set; }

    /// <summary>0 = Acrylic, 1 = Mica, 2 = Mica Alt, 3 = solid.</summary>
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

    public bool CanStart => !IsBusy && !FfmpegMissing && Items.Any(i => i.CanConvert || i.State == ItemState.Reading);

    public string ConvertButtonText
    {
        get
        {
            if (IsBusy) return "Converting…";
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
    }

    // ---------------- FFmpeg ----------------

    /// <summary>Loads the built-in FFmpeg and works out which formats it can produce.</summary>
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
        EngineDescription = $"Audio engine: FFmpeg {caps!.Version}, built in.";

        foreach (var item in Items.Where(i => i.Info is null && i.State is ItemState.Reading or ItemState.Unsupported))
            item.ProbeTask = ProbeAsync(item);
    }

    /// <summary>Replaces the format list, keeping the current selection when it is still available.</summary>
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

    // ---------------- Queue ----------------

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
            item.Details = $"{info.Summary} · {ConversionItem.FormatSize(item.SourceSize)}";
            item.State = info.HasAudio ? ItemState.Ready : ItemState.Unsupported;
            if (!info.HasAudio) item.Error = "This file has no audio track.";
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

    // ---------------- Conversion ----------------

    public void Cancel()
    {
        _cts?.Cancel();
        StatusMessage = "Canceling…";
    }

    public async Task ConvertAsync()
    {
        if (IsBusy || _ffmpeg is not { } ff) return;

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
        if (batch.Count == 0) batch = Items.Where(i => i.CanConvert).ToList(); // "Convert again"
        if (batch.Count == 0) return;

        SaveSettings();
        var options = new ConversionOptions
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
            UseCustomFolder ? OutputFolder : null, PreserveFolderStructure, (ExistingFilePolicy)Math.Max(0, ExistingPolicyIndex));

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _batch = batch;
        foreach (var item in batch) item.ResetForRun();
        IsBusy = true;
        OverallProgress = 0;
        StatusMessage = $"Converting {batch.Count} file{(batch.Count == 1 ? "" : "s")} to {SelectedFormat.Name}…";

        var stopwatch = Stopwatch.StartNew();
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var gate = new SemaphoreSlim(Math.Clamp((int)ParallelJobs, 1, MaxParallelJobs));
        var running = new List<Task>();
        var converter = new AudioConverter(ff.Ffmpeg);

        try
        {
            foreach (var item in batch)
            {
                await gate.WaitAsync(ct);
                running.Add(RunOneAsync(item, converter, options, outputSettings, reserved, gate, ct));
            }
        }
        catch (OperationCanceledException) { }

        await Task.WhenAll(running);
        foreach (var item in batch.Where(i => i.State == ItemState.Queued)) item.State = ItemState.Canceled;

        stopwatch.Stop();
        IsBusy = false;
        _cts.Dispose();
        _cts = null;
        UpdateOverallProgress();
        StatusMessage = Summarize(batch, stopwatch.Elapsed);
    }

    private async Task RunOneAsync(
        ConversionItem item, AudioConverter converter, ConversionOptions options, OutputSettings outputSettings,
        HashSet<string> reserved, SemaphoreSlim gate, CancellationToken ct)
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

            // Runs on the UI thread, so the reserved-name set needs no lock.
            var output = OutputPlanner.Plan(item.SourcePath, item.SourceRoot, options.Format, outputSettings, reserved);
            if (output is null)
            {
                item.Error = null;
                item.Details = $"Skipped: {Path.GetFileName(Path.ChangeExtension(item.SourcePath, options.Format.Extension))} already exists";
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

    // ---------------- Settings ----------------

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
        SettingsStore.Save(_settings);
    }
}
