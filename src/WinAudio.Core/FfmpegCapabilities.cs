using System.Diagnostics;
using System.Text.RegularExpressions;

namespace WinAudio.Core;

/// <summary>What a particular ffmpeg.exe can encode and write, read from its -encoders and -muxers lists.</summary>
public sealed partial class FfmpegCapabilities
{
    private readonly HashSet<string> _encoders;
    private readonly HashSet<string> _muxers;

    public FfmpegCapabilities(IEnumerable<string> encoders, IEnumerable<string> muxers, string version)
    {
        _encoders = new(encoders, StringComparer.Ordinal);
        _muxers = new(muxers, StringComparer.Ordinal);
        Version = version;
    }

    /// <summary>The version string from "ffmpeg -version", e.g. "8.1.2".</summary>
    public string Version { get; }

    public bool HasEncoder(string name) => _encoders.Contains(name);
    public bool HasMuxer(string name) => _muxers.Contains(name);

    /// <summary>A preset works if its codec (or the format's) can be encoded.</summary>
    public bool Supports(AudioFormat format, QualityPreset preset) =>
        CodecsFor(preset.Codec ?? format.Codec).Any(HasEncoder);

    /// <summary>A format is offered if its muxer exists and at least one of its presets can be encoded.</summary>
    public bool Supports(AudioFormat format) =>
        HasMuxer(format.Muxer) && format.Presets.Any(p => Supports(format, p));

    private static IEnumerable<string> CodecsFor(string codec) => codec switch
    {
        // "Match source bit depth" can pick any of these; the common one is required.
        AudioFormat.AutoPcmLittleEndian => ["pcm_s16le"],
        AudioFormat.AutoPcmBigEndian => ["pcm_s16be"],
        _ => [codec],
    };

    public static async Task<FfmpegCapabilities> ReadAsync(string ffmpegPath, CancellationToken ct = default)
    {
        // An encoder can be requested by its own name or by its codec's name ("g722" or "adpcm_g722").
        var encoderText = await RunAsync(ffmpegPath, "-encoders", ct).ConfigureAwait(false);
        var encoders = Parse(encoderText, EncoderLine()).Concat(Parse(encoderText, EncoderCodec()));
        var muxers = Parse(await RunAsync(ffmpegPath, "-muxers", ct).ConfigureAwait(false), MuxerLine());
        var versionText = await RunAsync(ffmpegPath, "-version", ct).ConfigureAwait(false);
        var version = VersionLine().Match(versionText) is { Success: true } m ? m.Groups[1].Value : "unknown";
        return new FfmpegCapabilities(encoders, muxers, version);
    }

    private static List<string> Parse(string output, Regex line) =>
        output.Split('\n').Select(l => line.Match(l)).Where(m => m.Success).Select(m => m.Groups[1].Value).ToList();

    private static async Task<string> RunAsync(string exe, string arg, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("-hide_banner");
        psi.ArgumentList.Add(arg);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Could not start ffmpeg.");
        var stdout = p.StandardOutput.ReadToEndAsync(ct);
        _ = p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct).ConfigureAwait(false);
        return await stdout.ConfigureAwait(false);
    }

    // " A....D libmp3lame   libmp3lame MP3 ..." (type letter, then five flag columns)
    [GeneratedRegex(@"^ [VAS][\.A-Z]{5} (\S+)")]
    private static partial Regex EncoderLine();

    // "... G.722 ADPCM (codec adpcm_g722)"
    [GeneratedRegex(@"^ [VAS][\.A-Z]{5} \S+ .*\(codec (\S+)\)\s*$")]
    private static partial Regex EncoderCodec();

    // "  E  mp3   MP3 (MPEG audio layer 3)" or " DE  wav ..."
    [GeneratedRegex(@"^ [D ]E[ d]? +(\S+)")]
    private static partial Regex MuxerLine();

    [GeneratedRegex(@"ffmpeg version (\S+)")]
    private static partial Regex VersionLine();
}
