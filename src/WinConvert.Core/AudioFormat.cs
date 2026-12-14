namespace WinConvert.Core;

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

public sealed class AudioFormat
{
    public const string AutoPcmLittleEndian = "auto-pcm-le";
    public const string AutoPcmBigEndian = "auto-pcm-be";

    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Extension { get; init; }
    public required string Category { get; init; }
    public required string Description { get; init; }
    public required string Codec { get; init; }
    public required string Muxer { get; init; }

    public IReadOnlyList<string> ExtraArgs { get; init; } = [];
    public IReadOnlyList<QualityPreset> Presets { get; init; } = [new("Default", [])];
    public int DefaultPreset { get; init; }

    public IReadOnlyList<int>? SampleRates { get; init; }
    public int MaxChannels { get; init; } = 8;
    public int? FixedChannels { get; init; }
    public string? ChannelLayouts { get; init; }

    public Func<int, int, int>? MaxKbps { get; init; }

    public bool Lossless { get; init; }
    public bool SupportsCoverArt { get; init; }
    public bool Experimental { get; init; }

    public string DisplayName => $"{Name} (.{Extension})";

    public QualityPreset GetPreset(int index) =>
        index >= 0 && index < Presets.Count ? Presets[index] : Presets[DefaultPreset];

    public override string ToString() => DisplayName;
}
