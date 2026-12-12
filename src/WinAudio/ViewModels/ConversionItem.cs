using CommunityToolkit.Mvvm.ComponentModel;
using WinAudio.Core;

namespace WinAudio.ViewModels;

public enum ItemState { Reading, Ready, Unsupported, Queued, Converting, Done, Skipped, Failed, Canceled }

/// <summary>One file in the queue.</summary>
public sealed partial class ConversionItem : ObservableObject
{
    public ConversionItem(string sourcePath, string? sourceRoot)
    {
        SourcePath = sourcePath;
        SourceRoot = sourceRoot;
        Details = "Reading file…";
    }

    public string SourcePath { get; }
    /// <summary>The folder the user added that contains this file, if it came from a folder.</summary>
    public string? SourceRoot { get; }
    public string FileName => Path.GetFileName(SourcePath);
    public long SourceSize { get; set; }
    public MediaInfo? Info { get; set; }
    public Task? ProbeTask { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusGlyph), nameof(ShowProgress), nameof(IsSuccessTone),
        nameof(IsCriticalTone), nameof(IsAccentTone), nameof(IsNeutralTone),
        nameof(IsDone), nameof(IsReading), nameof(ShowIcon), nameof(CanRemove), nameof(IsQueued))]
    public partial ItemState State { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial double Progress { get; set; }

    [ObservableProperty]
    public partial string Details { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? Error { get; set; }

    [ObservableProperty]
    public partial string? OutputPath { get; set; }

    public bool HasError => !string.IsNullOrEmpty(Error);
    public bool IsDone => State == ItemState.Done;
    public bool IsReading => State == ItemState.Reading;
    public bool IsQueued => State == ItemState.Queued;
    public bool ShowIcon => State != ItemState.Reading;
    public bool ShowProgress => State is ItemState.Converting or ItemState.Queued;
    public bool CanRemove => State is not (ItemState.Converting or ItemState.Queued);
    public bool CanConvert => Info?.HasAudio == true;

    public string StatusText => State switch
    {
        ItemState.Reading => "",
        ItemState.Ready => "Ready",
        ItemState.Unsupported => "Can't convert",
        ItemState.Queued => "Waiting",
        ItemState.Converting => $"{Progress:0}%",
        ItemState.Done => "Done",
        ItemState.Skipped => "Skipped",
        ItemState.Failed => "Failed",
        ItemState.Canceled => "Canceled",
        _ => "",
    };

    public string StatusGlyph => State switch
    {
        ItemState.Done => "",        // Completed
        ItemState.Failed => "",      // ErrorBadge
        ItemState.Unsupported => "", // Warning
        ItemState.Skipped => "",     // Forward
        ItemState.Canceled => "",    // Cancel
        ItemState.Converting => "",  // Sync
        ItemState.Queued => "",      // Clock
        _ => "",                     // Audio
    };

    // Which colour the status icon uses. The brushes themselves are {ThemeResource}s in XAML,
    // so they follow light/dark theme changes.
    public bool IsSuccessTone => State == ItemState.Done;
    public bool IsCriticalTone => State is ItemState.Failed or ItemState.Unsupported;
    public bool IsAccentTone => State == ItemState.Converting;
    public bool IsNeutralTone => ShowIcon && !IsSuccessTone && !IsCriticalTone && !IsAccentTone;

    public void ResetForRun()
    {
        Progress = 0;
        Error = null;
        OutputPath = null;
        State = ItemState.Queued;
    }

    public static string FormatSize(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.##} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.#} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0} KB",
        _ => $"{bytes} B",
    };
}
