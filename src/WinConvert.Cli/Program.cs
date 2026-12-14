using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinConvert.Core;
using WinConvert.Core.Video;

namespace WinConvert.Cli;

internal sealed class UsageException(string message) : Exception(message);

internal static class ExitCodes
{
    public const int Ok = 0;
    public const int SomeFailed = 1;
    public const int Usage = 2;
    public const int NoEngine = 3;
    public const int Canceled = 130;
}

internal static class Program
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Version =>
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "1.0.0";

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        try
        {
            return await RunAsync(args);
        }
        catch (UsageException ex)
        {
            Console.Error.WriteLine($"winconvert-cli: {ex.Message}");
            Console.Error.WriteLine("Run \"winconvert-cli help\" for usage.");
            return ExitCodes.Usage;
        }
        catch (EngineMissingException)
        {
            return EngineMissing();
        }
    }

    private static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "help" or "-h" or "--help" or "/?")
        {
            Console.WriteLine(Help.Text(args.ElementAtOrDefault(1)));
            return ExitCodes.Ok;
        }
        if (args[0] is "--version" or "version")
        {
            var engine = FindEngine();
            var caps = engine is null ? null : await FfmpegCapabilities.ReadAsync(engine.Ffmpeg);
            Console.WriteLine($"winconvert-cli {Version}");
            Console.WriteLine(caps is null ? "FFmpeg: not found" : $"FFmpeg {caps.Version}");
            return ExitCodes.Ok;
        }

        var rest = args.Skip(1).ToArray();
        if (rest.Any(a => a is "-h" or "--help"))
        {
            Console.WriteLine(Help.Text(args[0]));
            return ExitCodes.Ok;
        }
        return args[0] switch
        {
            "convert" => await ConvertCommand.RunAsync(ArgParser.Parse(rest, ConvertCommand.Options)),
            "formats" => await FormatsAsync(ArgParser.Parse(rest, [new("json")])),
            "probe" => await ProbeAsync(ArgParser.Parse(rest, [new("json")])),
            "presets" => Presets(ArgParser.Parse(rest, [new("json")])),
            "encoders" => await EncodersAsync(ArgParser.Parse(rest, [new("json")])),
            _ => throw new UsageException($"Unknown command \"{args[0]}\". Commands: convert, formats, probe, presets, encoders, help."),
        };
    }

    public static FfmpegLocator.FfmpegPaths? FindEngine()
    {
        var overrideDir = Environment.GetEnvironmentVariable("WINCONVERT_FFMPEG");
        return string.IsNullOrWhiteSpace(overrideDir) ? FfmpegLocator.FindBuiltIn() : FfmpegLocator.Find(overrideDir);
    }

    public static FfmpegLocator.FfmpegPaths RequireEngine() =>
        FindEngine() ?? throw new EngineMissingException();

    public static void WriteJson<T>(T value) => Console.WriteLine(JsonSerializer.Serialize(value, Json));

    private static async Task<int> FormatsAsync(ParsedArgs a)
    {
        a.MaxPositionals(1);
        var engine = FindEngine();
        if (engine is null) return EngineMissing();
        var caps = await FfmpegCapabilities.ReadAsync(engine.Ffmpeg);

        if (a.Positionals.Count == 1)
        {
            var f = FindFormat(a.Positionals[0], caps);
            var presets = f.Presets.Select((p, i) => new
            {
                Number = i + 1,
                p.Label,
                Default = i == f.DefaultPreset,
                Available = caps.Supports(f, p),
            }).ToList();
            if (a.Has("json"))
            {
                WriteJson(new
                {
                    f.Id, f.Name, f.Extension, f.Category, f.Description, f.Lossless,
                    CoverArt = f.SupportsCoverArt, f.MaxChannels, f.FixedChannels, f.SampleRates, Presets = presets,
                });
                return ExitCodes.Ok;
            }
            Console.WriteLine($"{f.Name} (.{f.Extension}), id \"{f.Id}\"");
            Console.WriteLine($"{f.Category}. {f.Description}");
            if (f.SampleRates is { } rates) Console.WriteLine($"Sample rates: {string.Join(", ", rates)} Hz");
            Console.WriteLine(f.FixedChannels is { } fc ? $"Channels: always {fc}" : $"Channels: up to {f.MaxChannels}");
            Console.WriteLine($"Keeps album art: {(f.SupportsCoverArt ? "yes" : "no")}");
            Console.WriteLine();
            Console.WriteLine("Quality (-q):");
            foreach (var p in presets)
                Console.WriteLine($"  {p.Number,2}  {p.Label}{(p.Default ? "  [default]" : "")}{(p.Available ? "" : "  (not available)")}");
            return ExitCodes.Ok;
        }

        var all = FormatCatalog.All.Where(caps.Supports).ToList();
        if (a.Has("json"))
        {
            WriteJson(all.Select(f => new { f.Id, f.Name, f.Extension, f.Category, f.Lossless }));
            return ExitCodes.Ok;
        }
        Console.WriteLine("Video (keeps the picture; see \"winconvert-cli help convert\" for video options)");
        foreach (var c in VideoCatalog.Containers)
            Console.WriteLine($"  {c.Id,-12} {c.Name}: {string.Join(", ", c.Codecs.Where(x => x != VideoCodec.Copy).Select(x => VideoCatalog.CodecName(x).Split(' ')[0]))}");
        Console.WriteLine();
        Console.WriteLine("Audio (with --audio-only for WebM; other audio ids need nothing extra)");
        foreach (var group in all.GroupBy(f => f.Category))
        {
            Console.WriteLine(group.Key);
            foreach (var f in group) Console.WriteLine($"  {f.Id,-12} {f.Name} (.{f.Extension})");
            Console.WriteLine();
        }
        Console.WriteLine("Use the id with -f. \"winconvert-cli formats <id>\" lists its quality settings.");
        return ExitCodes.Ok;
    }

    public static AudioFormat FindFormat(string id, FfmpegCapabilities caps)
    {
        var f = FormatCatalog.All.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase))
             ?? FormatCatalog.All.FirstOrDefault(x => string.Equals(x.Extension, id.TrimStart('.'), StringComparison.OrdinalIgnoreCase))
             ?? throw new UsageException($"Unknown format \"{id}\". Run \"winconvert-cli formats\" to list them.");
        if (!caps.Supports(f)) throw new UsageException($"{f.Name} isn't available in this copy of WinConvert.");
        return f;
    }

    private static async Task<int> ProbeAsync(ParsedArgs a)
    {
        if (a.Positionals.Count == 0) throw new UsageException("Give at least one file to probe.");
        var engine = FindEngine();
        if (engine is null) return EngineMissing();
        var prober = new MediaProber(engine.Ffprobe);
        var files = InputExpander.Expand(a.Positionals).Select(x => x.File).ToList();
        if (files.Count == 0) throw new UsageException("No matching files found.");

        var results = new List<object>();
        var failed = false;
        foreach (var file in files)
        {
            try
            {
                var info = await prober.ProbeAsync(file);
                if (a.Has("json"))
                {
                    results.Add(new
                    {
                        File = file,
                        Container = info.ContainerName,
                        info.Codec,
                        info.SampleRate,
                        info.Channels,
                        info.BitsPerSample,
                        DurationSeconds = info.Duration?.TotalSeconds,
                        info.BitRate,
                        HasAudio = info.HasAudio,
                        HasCoverArt = info.CoverStreamIndex is not null,
                        info.Tags,
                    });
                    continue;
                }
                Console.WriteLine(file);
                Console.WriteLine($"  {info.Summary}{(info.CoverStreamIndex is null ? "" : " · album art")}");
                foreach (var (k, v) in info.Tags.OrderBy(t => t.Key, StringComparer.OrdinalIgnoreCase))
                    Console.WriteLine($"  {k}: {v}");
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or InvalidOperationException)
            {
                failed = true;
                if (a.Has("json")) results.Add(new { File = file, Error = ex.Message });
                else Console.Error.WriteLine($"{file}: {ex.Message}");
            }
        }
        if (a.Has("json")) WriteJson(results);
        return failed ? ExitCodes.SomeFailed : ExitCodes.Ok;
    }

    private static int Presets(ParsedArgs a)
    {
        a.MaxPositionals(0);
        var store = new PresetStore(Environment.GetEnvironmentVariable("WINCONVERT_PRESETS"));
        var presets = store.Load();
        if (a.Has("json"))
        {
            WriteJson(new
            {
                Saved = presets,
                BuiltIn = VideoPresets.All.Select(p => new { p.Category, p.Name, p.Description }),
            });
            return ExitCodes.Ok;
        }
        Console.WriteLine("Your presets (saved in WinConvert):");
        if (presets.Count == 0) Console.WriteLine("  none yet. Save one in WinConvert with the Presets button.");
        foreach (var p in presets)
        {
            var parts = new List<string>();
            if (p.Video is { } v)
            {
                var o = v.ToOptions();
                parts.Add($"{o.Container.Name}, {VideoCatalog.CodecName(o.Codec)}");
                if (o.MaxHeight > 0) parts.Add($"up to {o.MaxHeight}p");
            }
            else
            {
                var f = FormatCatalog.Get(p.FormatId);
                parts.Add($"{f.Name}, {f.GetPreset(p.Quality).Label}");
                if (p.SampleRate > 0) parts.Add($"{p.SampleRate} Hz");
                if (p.Channels > 0) parts.Add(p.Channels == 1 ? "mono" : "stereo");
                if (p.Normalize) parts.Add("even out loudness");
                if (!p.KeepMetadata) parts.Add("no tags");
                if (!p.KeepCoverArt) parts.Add("no album art");
            }
            if (!string.IsNullOrWhiteSpace(p.NamePattern)) parts.Add($"names \"{p.NamePattern}\"");
            Console.WriteLine($"  {p.Name}: {string.Join(", ", parts)}");
        }
        Console.WriteLine();
        Console.WriteLine("Built-in video presets:");
        foreach (var group in VideoPresets.All.GroupBy(p => p.Category))
        {
            Console.WriteLine($"  {group.Key}");
            foreach (var p in group) Console.WriteLine($"    {p.Name}: {p.Description}");
        }
        Console.WriteLine();
        Console.WriteLine("Use one with: winconvert-cli convert <files> -p \"name\"");
        return ExitCodes.Ok;
    }

    private static async Task<int> EncodersAsync(ParsedArgs a)
    {
        a.MaxPositionals(0);
        var engine = FindEngine();
        if (engine is null) return EngineMissing();
        var caps = await FfmpegCapabilities.ReadAsync(engine.Ffmpeg);
        var working = await EncoderProbe.DetectAsync(engine.Ffmpeg, caps);
        var list = VideoCatalog.Encoders.Where(e => caps.HasEncoder(e.FfmpegName)).Select(e => new
        {
            Codec = VideoCatalog.CodecName(e.Codec),
            e.Name,
            Vendor = e.Vendor.ToString().ToLowerInvariant(),
            Ffmpeg = e.FfmpegName,
            Works = working.Contains(e.FfmpegName),
        }).ToList();
        var vsr = await RtxVsr.CheckAsync(engine.Ffmpeg, working.Contains("h264_nvenc"));
        if (a.Has("json"))
        {
            WriteJson(new { Encoders = list, RtxVideoSuperResolution = vsr.ToString().ToLowerInvariant() });
            return ExitCodes.Ok;
        }
        foreach (var group in list.GroupBy(e => e.Codec))
        {
            Console.WriteLine(group.Key);
            foreach (var e in group) Console.WriteLine($"  {(e.Works ? "yes" : "no "),-4} {e.Name}");
        }
        Console.WriteLine();
        Console.WriteLine("\"no\" means this PC has no graphics card that supports it. Choose one with --encoder cpu|nvidia|amd|intel.");
        Console.WriteLine();
        Console.WriteLine($"AI upscaling (--upscaler rtx): {RtxVsr.Describe(vsr)}");
        if (vsr == RtxVsrStatus.TurnedOff) Console.WriteLine(RtxVsr.SetupSteps.Replace("Come back and choose Check again", "Run this command again"));
        return ExitCodes.Ok;
    }

    public static int EngineMissing()
    {
        Console.Error.WriteLine("winconvert-cli: the built-in audio engine (the ffmpeg folder next to winconvert-cli.exe) is missing. Reinstall WinConvert.");
        return ExitCodes.NoEngine;
    }
}

internal sealed class EngineMissingException : Exception;
