using System.Diagnostics;
using System.Globalization;
using WinConvert.Core;
using WinConvert.Core.Video;

namespace WinConvert.Cli;

internal static class ConvertCommand
{
    public static OptionSpec[] Options => [.. AudioOptions, .. VideoArgs.Options];

    private static readonly OptionSpec[] AudioOptions =
    [
        new("format", 'f', true),
        new("quality", 'q', true),
        new("preset", 'p', true),
        new("output", 'o', true),
        new("keep-structure"),
        new("name", 'n', true),
        new("if-exists", null, true),
        new("rate", 'r', true),
        new("channels", 'c', true),
        new("normalize"),
        new("no-tags"),
        new("no-cover"),
        new("jobs", 'j', true),
        new("recycle-originals"),
        new("dry-run"),
        new("json"),
        new("quiet"),
    ];

    private sealed class FileResult
    {
        public required string Input { get; init; }
        public string? Output { get; set; }
        public string Status { get; set; } = "pending";
        public string? Error { get; set; }
        public double? Seconds { get; set; }
        public bool OriginalRecycled { get; set; }
        public string? RecycleError { get; set; }
        public string? Root { get; init; }
        public MediaInfo? Info { get; set; }
        public double Progress { get; set; }
        public string? QualityNote { get; set; }
        public string? Note { get; set; }
    }

    public static async Task<int> RunAsync(ParsedArgs a)
    {
        if (a.Positionals.Count == 0) throw new UsageException("Give at least one file or folder to convert.");
        var json = a.Has("json");
        var quiet = a.Has("quiet");

        var engine = Program.FindEngine();
        if (engine is null) return Program.EngineMissing();
        var caps = await FfmpegCapabilities.ReadAsync(engine.Ffmpeg);

        SavedPreset? saved = null;
        VideoPreset? builtIn = null;
        if (a.Get("preset") is { } presetName)
        {
            var store = new PresetStore(Environment.GetEnvironmentVariable("WINCONVERT_PRESETS"));
            saved = store.Find(presetName);
            builtIn = saved is null ? VideoPresets.Find(presetName) : null;
            if (saved is null && builtIn is null)
                throw new UsageException($"No preset named \"{presetName}\". Run \"winconvert-cli presets\" to list them.");
        }

        var requested = a.Get("format");
        var videoMode = !a.Has("audio-only") &&
            (requested is not null ? VideoCatalog.FindContainer(requested) is not null : saved?.IsVideo == true || builtIn is not null);
        if (!videoMode && a.Has("audio-only") && (saved?.IsVideo == true || builtIn is not null) && requested is null)
            throw new UsageException("That's a video preset. Drop --audio-only, or choose an audio format with -f.");

        AudioFormat? format = null;
        var quality = -1;
        string formatId, formatName, extension;
        int defaultJobs;
        Func<MediaInfo, string?> unsupported;
        Func<FileResult, IProgress<double>, CancellationToken, Task<string?>> convertOne;

        if (videoMode)
        {
            var baseOptions = saved?.Video?.ToOptions() ?? builtIn?.Options
                ?? VideoPresets.Default.Options with { AudioTracks = TrackSelection.All, Subtitles = TrackSelection.All, BurnIn = BurnIn.None };
            var video = VideoArgs.Apply(a, baseOptions);
            var working = video.Codec == VideoCodec.Copy || video.Encoder == EncoderPreference.Cpu
                ? new HashSet<string>(VideoCatalog.Encoders.Where(e => !e.IsHardware && caps.HasEncoder(e.FfmpegName)).Select(e => e.FfmpegName))
                : await EncoderProbe.DetectAsync(engine.Ffmpeg, caps);
            var encoder = VideoCatalog.ResolveEncoder(video.Codec, video.Encoder, working);
            if (video.Upscaler == Upscaler.RtxVsr && video.Codec != VideoCodec.Copy)
            {
                var hasNvidia = working.Contains("h264_nvenc") || (await EncoderProbe.DetectAsync(engine.Ffmpeg, caps)).Contains("h264_nvenc");
                var status = await RtxVsr.CheckAsync(engine.Ffmpeg, hasNvidia);
                if (status != RtxVsrStatus.Available)
                {
                    if (!quiet && !json) Console.Error.WriteLine($"note: {RtxVsr.Describe(status)} Using standard scaling.");
                    video = video with { Upscaler = Upscaler.Standard };
                }
            }
            if (video.Codec != VideoCodec.Copy && encoder is null)
                throw new UsageException($"No {VideoCatalog.CodecName(video.Codec)} encoder is available.");
            if (encoder is not null && video.Encoder is EncoderPreference.Nvidia or EncoderPreference.Amd or EncoderPreference.Intel && !encoder.IsHardware && !quiet && !json)
                Console.Error.WriteLine($"note: that GPU can't encode {VideoCatalog.CodecName(video.Codec)} on this PC, so {encoder.Name} is used.");
            formatId = video.Container.Id;
            formatName = encoder is null ? $"{video.Container.Name} (copying the video)" : $"{video.Container.Name} with {encoder.Name}";
            extension = video.Container.Extension;
            defaultJobs = encoder is null ? 4 : encoder.IsHardware ? 2 : 1;
            unsupported = info => info.HasVideo ? null : "The file has no video track. Add --audio-only and an audio format to convert its sound.";
            var converter = new VideoConverter(engine.Ffmpeg);
            convertOne = (item, progress, ct) => converter.ConvertAsync(item.Input, item.Output!, item.Info!, video, encoder, progress, ct);
        }
        else
        {
            var audioId = requested ?? saved?.FormatId
                ?? throw new UsageException("Choose a format with -f (for example -f mp3 or -f mp4), or a preset with -p.");
            format = Program.FindFormat(audioId, caps);
            var formatChanged = saved is not null && saved.FormatId != format.Id;
            quality = a.Get("quality") is { } q ? ParseQuality(q, format, caps)
                : saved is not null && !formatChanged ? saved.Quality : format.DefaultPreset;
            if (!caps.Supports(format, format.GetPreset(quality)))
                throw new UsageException($"That {format.Name} quality isn't available in this copy of WinConvert.");
            var options = new ConversionOptions
            {
                Format = format,
                PresetIndex = quality,
                SampleRate = a.Get("rate") is { } r ? ParseRate(r) : saved?.SampleRate ?? 0,
                Channels = a.Get("channels") is { } c ? ParseChannels(c) : saved?.Channels ?? 0,
                Normalize = a.Has("normalize") || (saved?.Normalize ?? false),
                KeepMetadata = !a.Has("no-tags") && (saved?.KeepMetadata ?? true),
                KeepCoverArt = !a.Has("no-cover") && (saved?.KeepCoverArt ?? true),
            };
            formatId = format.Id;
            formatName = format.Name;
            extension = format.Extension;
            defaultJobs = Math.Clamp(Environment.ProcessorCount - 1, 1, 16);
            unsupported = info => info.HasAudio ? null : "The file has no audio track.";
            var converter = new AudioConverter(engine.Ffmpeg);
            convertOne = async (item, progress, ct) =>
            {
                await converter.ConvertAsync(item.Input, item.Output!, item.Info!, options, progress, ct);
                return null;
            };
        }

        var pattern = a.Get("name") ?? saved?.NamePattern;
        if (NamePattern.Validate(pattern) is { } patternError) throw new UsageException($"--name: {patternError}");

        var policy = a.Get("if-exists")?.ToLowerInvariant() switch
        {
            null or "rename" => ExistingFilePolicy.Rename,
            "overwrite" or "replace" => ExistingFilePolicy.Overwrite,
            "skip" => ExistingFilePolicy.Skip,
            var other => throw new UsageException($"--if-exists must be rename, overwrite or skip, not \"{other}\"."),
        };

        string? outputDir = null;
        if (a.Get("output") is { } o)
            outputDir = Path.GetFullPath(o);
        if (a.Has("keep-structure") && outputDir is null)
            throw new UsageException("--keep-structure only applies with --output.");
        var outputSettings = new OutputSettings(outputDir, a.Has("keep-structure"), policy, pattern);

        var maxJobs = Environment.ProcessorCount;
        var jobs = defaultJobs;
        if (a.Get("jobs") is { } j)
        {
            if (!int.TryParse(j, NumberStyles.Integer, CultureInfo.InvariantCulture, out jobs) || jobs < 1)
                throw new UsageException("--jobs must be a whole number of 1 or more.");
            jobs = Math.Min(jobs, maxJobs);
        }

        var inputs = InputExpander.Expand(a.Positionals);
        if (inputs.Count == 0) throw new UsageException("No audio or video files found.");
        var results = inputs.Select(i => new FileResult { Input = i.File, Root = i.Root }).ToList();

        using var cts = new CancellationTokenSource();
        var cancelPresses = 0;
        Console.CancelKeyPress += (_, e) =>
        {
            if (Interlocked.Increment(ref cancelPresses) == 1)
            {
                e.Cancel = true;
                cts.Cancel();
                return;
            }
            AudioConverter.KillAll();
        };

        var display = new ProgressDisplay(enabled: !quiet && !Console.IsErrorRedirected);
        var stopwatch = Stopwatch.StartNew();

        var prober = new MediaProber(engine.Ffprobe);
        var probeGate = new SemaphoreSlim(Math.Clamp(Environment.ProcessorCount / 2, 2, 8));
        display.Status($"Reading {results.Count} file{(results.Count == 1 ? "" : "s")}…");
        await Task.WhenAll(results.Select(async item =>
        {
            await probeGate.WaitAsync();
            try
            {
                item.Info = await prober.ProbeAsync(item.Input, cts.Token);
                if (unsupported(item.Info) is { } reason)
                {
                    item.Status = "unsupported";
                    item.Error = reason;
                }
            }
            catch (OperationCanceledException) { item.Status = "canceled"; }
            catch (Exception ex) when (ex is InvalidDataException or IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                item.Status = "unsupported";
                item.Error = $"Not a readable audio or video file ({ex.Message.TrimEnd('.')}).";
            }
            finally
            {
                probeGate.Release();
            }
        }));

        string? advice = null;
        if (format is not null)
        {
            foreach (var item in results.Where(r => r.Info is not null))
                item.QualityNote = QualityAdvisor.CheckFile(item.Info!, format, quality);
            advice = QualityAdvisor.Advise(results.Where(r => r.Info is not null).Select(r => r.Info!), format, quality);
        }
        if (advice is not null && !json && !quiet)
        {
            display.Clear();
            Console.Error.WriteLine($"note: {advice}");
        }

        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in results.Where(r => r.Status == "pending"))
        {
            item.Output = OutputPlanner.Plan(item.Input, item.Root, extension, outputSettings, reserved, item.Info);
            if (item.Output is null)
            {
                item.Status = "skipped";
                item.Output = OutputPlanner.TargetPath(item.Input, item.Root, extension, outputSettings, item.Info);
                item.Error = "A file with that name already exists.";
            }
        }
        foreach (var item in results.Where(r => r.Status is "unsupported" or "skipped"))
            Report(item, json, display);

        var toConvert = results.Where(r => r.Status == "pending").ToList();
        if (a.Has("dry-run"))
        {
            foreach (var item in toConvert)
            {
                item.Status = "planned";
                Report(item, json, display);
            }
            display.Clear();
            return Finish(results, formatId, stopwatch.Elapsed, json, quiet, dryRun: true, advice);
        }

        var gate = new SemaphoreSlim(jobs);
        var tasks = new List<Task>();
        var finished = 0;
        void UpdateProgress()
        {
            var running = toConvert.Where(r => r.Status == "converting").Select(r => r.Progress).Sum();
            var overall = toConvert.Count == 0 ? 1 : (finished + running) / toConvert.Count;
            display.Status($"[{finished}/{toConvert.Count}] {overall:P0} converting to {formatName}…");
        }

        try
        {
            foreach (var item in toConvert)
            {
                await gate.WaitAsync(cts.Token);
                tasks.Add(Task.Run(async () =>
                {
                    var sw = Stopwatch.StartNew();
                    try
                    {
                        item.Status = "converting";
                        var progress = new SyncProgress(p => { item.Progress = p; UpdateProgress(); });
                        item.Note = await convertOne(item, progress, cts.Token);
                        item.Status = "converted";
                        item.Seconds = Math.Round(sw.Elapsed.TotalSeconds, 2);
                        if (a.Has("recycle-originals"))
                        {
                            try
                            {
                                Originals.MoveToRecycleBin(item.Input);
                                item.OriginalRecycled = true;
                            }
                            catch (IOException ex)
                            {
                                item.RecycleError = ex.Message;
                            }
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        item.Status = "canceled";
                    }
                    catch (Exception ex)
                    {
                        item.Status = "failed";
                        item.Error = ex.Message;
                    }
                    finally
                    {
                        Interlocked.Increment(ref finished);
                        gate.Release();
                        Report(item, json, display);
                        UpdateProgress();
                    }
                }));
            }
        }
        catch (OperationCanceledException) { }

        await Task.WhenAll(tasks);
        foreach (var item in toConvert.Where(r => r.Status == "pending")) item.Status = "canceled";
        display.Clear();
        return Finish(results, formatId, stopwatch.Elapsed, json, quiet, dryRun: false, advice);
    }

    private static readonly object ReportLock = new();

    private static void Report(FileResult item, bool json, ProgressDisplay display)
    {
        if (json) return;
        lock (ReportLock)
        {
            display.Clear();
            switch (item.Status)
            {
                case "converted":
                    Console.WriteLine($"converted  {item.Input} -> {item.Output}");
                    if (item.OriginalRecycled) Console.WriteLine($"recycled   {item.Input}");
                    if (item.Note is not null) Console.Error.WriteLine($"note       {item.Input}: {item.Note}");
                    if (item.RecycleError is not null) Console.Error.WriteLine($"kept       {item.Input}: {item.RecycleError}");
                    break;
                case "planned":
                    Console.WriteLine($"would convert  {item.Input} -> {item.Output}");
                    break;
                case "skipped":
                    Console.WriteLine($"skipped    {item.Input}: {item.Output} already exists");
                    break;
                case "canceled":
                    break;
                default:
                    Console.Error.WriteLine($"{item.Status,-10} {item.Input}: {item.Error}");
                    break;
            }
            display.Redraw();
        }
    }

    private static int Finish(List<FileResult> results, string formatId, TimeSpan elapsed, bool json, bool quiet, bool dryRun, string? advice)
    {
        int Count(string s) => results.Count(r => r.Status == s);
        var failed = Count("failed") + Count("unsupported");
        var canceled = Count("canceled");

        if (json)
        {
            Program.WriteJson(new
            {
                Format = formatId,
                DryRun = dryRun ? true : (bool?)null,
                Converted = Count("converted"),
                Planned = dryRun ? Count("planned") : (int?)null,
                Skipped = Count("skipped"),
                Failed = failed,
                Canceled = canceled,
                Seconds = Math.Round(elapsed.TotalSeconds, 2),
                Note = advice,
                Files = results.Select(r => new
                {
                    r.Input, r.Output, r.Status, r.Error, r.Seconds, r.QualityNote, r.Note,
                    OriginalRecycled = r.OriginalRecycled ? true : (bool?)null,
                    r.RecycleError,
                }),
            });
        }
        else if (!quiet)
        {
            var parts = new List<string>
            {
                dryRun
                    ? $"Would convert {Count("planned")} of {results.Count} file{(results.Count == 1 ? "" : "s")}"
                    : $"Converted {Count("converted")} of {results.Count} file{(results.Count == 1 ? "" : "s")} in {elapsed.TotalSeconds:0.0}s",
            };
            if (failed > 0) parts.Add($"{failed} failed");
            if (Count("skipped") is var skipped and > 0) parts.Add($"{skipped} skipped");
            if (canceled > 0) parts.Add($"{canceled} canceled");
            Console.Error.WriteLine(string.Join(" · ", parts) + ".");
        }

        if (canceled > 0) return ExitCodes.Canceled;
        return failed > 0 ? ExitCodes.SomeFailed : ExitCodes.Ok;
    }

    private static int ParseQuality(string value, AudioFormat format, FfmpegCapabilities caps)
    {
        if (value.Equals("default", StringComparison.OrdinalIgnoreCase)) return format.DefaultPreset;
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 1 && n <= format.Presets.Count)
            return n - 1;
        var match = format.Presets.Select((p, i) => (p, i))
            .Where(x => x.p.Label.Contains(value, StringComparison.OrdinalIgnoreCase)).ToList();
        if (match.Count == 1) return match[0].i;
        throw new UsageException(
            $"--quality for {format.Name} is a number from 1 to {format.Presets.Count}. Run \"winconvert-cli formats {format.Id}\" to see them.");
    }

    private static int ParseRate(string value)
    {
        var v = value.Trim().ToLowerInvariant();
        if (v is "keep" or "original" or "0") return 0;
        var scale = 1.0;
        if (v.EndsWith("khz", StringComparison.Ordinal)) { v = v[..^3]; scale = 1000; }
        else if (v.EndsWith('k')) { v = v[..^1]; scale = 1000; }
        else if (v.EndsWith("hz", StringComparison.Ordinal)) v = v[..^2];
        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d * scale is var hz and >= 1000 and <= 768000)
            return (int)Math.Round(hz);
        throw new UsageException($"--rate must be a sample rate such as 44100, 48k or keep, not \"{value}\".");
    }

    private static int ParseChannels(string value) => value.Trim().ToLowerInvariant() switch
    {
        "keep" or "original" or "0" => 0,
        "1" or "mono" => 1,
        "2" or "stereo" => 2,
        _ => throw new UsageException($"--channels must be mono, stereo or keep, not \"{value}\"."),
    };
}

internal sealed class SyncProgress(Action<double> report) : IProgress<double>
{
    public void Report(double value) => report(value);
}

internal sealed class ProgressDisplay(bool enabled)
{
    private readonly object _lock = new();
    private string _line = "";
    private long _lastDraw;

    public void Status(string text)
    {
        if (!enabled) return;
        lock (_lock)
        {
            _line = text;
            var now = Environment.TickCount64;
            if (now - _lastDraw < 100) return;
            _lastDraw = now;
            Draw();
        }
    }

    public void Redraw()
    {
        if (!enabled) return;
        lock (_lock) Draw();
    }

    public void Clear()
    {
        if (!enabled) return;
        lock (_lock)
        {
            var width = Math.Max(1, SafeWidth() - 1);
            Console.Error.Write("\r" + new string(' ', width) + "\r");
        }
    }

    private void Draw()
    {
        var width = Math.Max(10, SafeWidth() - 1);
        var text = _line.Length > width ? _line[..width] : _line.PadRight(width);
        Console.Error.Write("\r" + text);
    }

    private static int SafeWidth()
    {
        try { return Console.BufferWidth; } catch (IOException) { return 80; }
    }
}
