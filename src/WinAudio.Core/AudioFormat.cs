namespace WinAudio.Core;

/// <summary>A quality choice for a format, e.g. "VBR V2" or "24-bit PCM".</summary>
/// <param name="Label">Text shown to the user.</param>
/// <param name="Args">Extra FFmpeg output arguments for this preset.</param>
/// <param name="Codec">Overrides the format's codec, e.g. a different PCM bit depth.</param>
public sealed record QualityPreset(string Label, IReadOnlyList<string> Args, string? Codec = null)
{
    public override string ToString() => Label;
}

public static class FormatCategory
{
    public const string Popular = "Popular";
    public const string Lossless = "Lossless";
    public const string Uncompressed = "Uncompressed";
    public const string Surround = "Surround & cinema";
    public const string Bluetooth = "Bluetooth";
    public const string Voice = "Voice & telephony";
    public const string Specialty = "Legacy & specialty";
}

/// <summary>An output format the app can produce.</summary>
public sealed class AudioFormat
{
    /// <summary>Picks PCM sample format to match the source's bit depth.</summary>
    public const string AutoPcmLittleEndian = "auto-pcm-le";
    public const string AutoPcmBigEndian = "auto-pcm-be";

    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>File extension without the dot.</summary>
    public required string Extension { get; init; }
    public required string Category { get; init; }
    public required string Description { get; init; }
    public required string Codec { get; init; }
    /// <summary>FFmpeg muxer name passed with -f.</summary>
    public required string Muxer { get; init; }

    public IReadOnlyList<string> ExtraArgs { get; init; } = [];
    public IReadOnlyList<QualityPreset> Presets { get; init; } = [new("Default", [])];
    public int DefaultPreset { get; init; }

    /// <summary>Sample rates the encoder accepts; null means any.</summary>
    public IReadOnlyList<int>? SampleRates { get; init; }
    public int MaxChannels { get; init; } = 8;
    /// <summary>When set, output always has exactly this many channels.</summary>
    public int? FixedChannels { get; init; }
    /// <summary>Channel layouts the encoder accepts (FFmpeg aformat syntax); null means any.</summary>
    public string? ChannelLayouts { get; init; }

    /// <summary>Highest bitrate (kbps) the encoder accepts for (sample rate, channels); null means no limit.</summary>
    public Func<int, int, int>? MaxKbps { get; init; }

    public bool Lossless { get; init; }
    public bool SupportsCoverArt { get; init; }
    public bool Experimental { get; init; }

    public string DisplayName => $"{Name} (.{Extension})";

    public QualityPreset GetPreset(int index) =>
        index >= 0 && index < Presets.Count ? Presets[index] : Presets[DefaultPreset];

    public override string ToString() => DisplayName;
}
