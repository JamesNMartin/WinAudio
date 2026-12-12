using System.Diagnostics;
using WinAudio.Core;

namespace WinAudio.Core.Tests;

/// <summary>Creates short test sources once, with FFmpeg's built-in signal generators.</summary>
public sealed class SourceFixture : IDisposable
{
    /// <summary>The FFmpeg under test: WINAUDIO_TEST_FFMPEG (a folder) if set, otherwise the one on this PC.</summary>
    public FfmpegLocator.FfmpegPaths Paths { get; }
    /// <summary>A full FFmpeg used only to generate test sources (needs lavfi and video encoders).</summary>
    public FfmpegLocator.FfmpegPaths Tool { get; }
    public string Dir { get; } = Path.Combine(Path.GetTempPath(), "WinAudioTests", Guid.NewGuid().ToString("N"));
    public Dictionary<string, string> Sources { get; } = [];

    public SourceFixture()
    {
        Tool = FfmpegLocator.Find() ?? throw new InvalidOperationException("FFmpeg not found; install it to run these tests.");
        var underTest = Environment.GetEnvironmentVariable("WINAUDIO_TEST_FFMPEG");
        Paths = string.IsNullOrWhiteSpace(underTest)
            ? Tool
            : FfmpegLocator.Find(underTest) ?? throw new InvalidOperationException($"No ffmpeg.exe and ffprobe.exe in {underTest}.");
        Directory.CreateDirectory(Dir);

        // Stereo 44.1 kHz MP3 with tags and cover art (built in steps so the audio keeps its length).
        Make("plain.mp3", "-f lavfi -i sine=frequency=440:sample_rate=44100:duration=2 -ac 2 -c:a libmp3lame -q:a 4");
        Make("cover.jpg", "-f lavfi -i color=c=red:s=64x64 -frames:v 1");
        Make("stereo_cover.mp3",
            $"-i {Sources["plain.mp3"]} -i {Sources["cover.jpg"]} -map 0:a -map 1:v -c copy -disposition:v:0 attached_pic " +
            "-id3v2_version 3 -metadata title=TestTitle -metadata artist=TestArtist");
        // 5.1 48 kHz 24-bit FLAC.
        Make("surround51.flac",
            "-f lavfi -i sine=frequency=330:sample_rate=48000:duration=2 " +
            "-af pan=5.1(side)|FL=c0|FR=c0|FC=c0|LFE=c0|SL=c0|SR=c0 -c:a flac -sample_fmt s32 -bits_per_raw_sample 24");
        // Mono 8 kHz lossy source.
        Make("mono8k.ogg", "-f lavfi -i sine=frequency=500:sample_rate=8000:duration=2 -c:a libvorbis");
        // 32-bit float 96 kHz stereo WAV.
        Make("float96k.wav",
            "-f lavfi -i sine=frequency=1000:sample_rate=96000:duration=2 -af pan=stereo|c0=c0|c1=c0 -c:a pcm_f32le");
    }

    private void Make(string name, string args)
    {
        var output = Path.Combine(Dir, name);
        var psi = new ProcessStartInfo(Tool.Ffmpeg) { RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in ("-hide_banner -loglevel error -y " + args).Split(' ')) psi.ArgumentList.Add(a);
        psi.ArgumentList.Add(output);
        using var p = Process.Start(psi)!;
        var err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"Could not create {name}: {err}");
        Sources[name] = output;
    }

    public void Dispose()
    {
        try { Directory.Delete(Dir, true); } catch { }
    }
}

public sealed class ConversionTests(SourceFixture fx) : IClassFixture<SourceFixture>
{
    public static TheoryData<string, string> FormatsBySource()
    {
        var data = new TheoryData<string, string>();
        foreach (var f in FormatCatalog.All)
            foreach (var s in new[] { "stereo_cover.mp3", "surround51.flac", "mono8k.ogg", "float96k.wav" })
                data.Add(f.Id, s);
        return data;
    }

    public static TheoryData<string, int> AllPresets()
    {
        var data = new TheoryData<string, int>();
        foreach (var f in FormatCatalog.All)
            for (var i = 0; i < f.Presets.Count; i++)
                data.Add(f.Id, i);
        return data;
    }

    [Fact]
    public async Task Ffmpeg_supports_every_catalog_format()
    {
        var caps = await FfmpegCapabilities.ReadAsync(fx.Paths.Ffmpeg);
        var missing = FormatCatalog.All.Where(f => !caps.Supports(f)).Select(f => f.Id).ToList();
        Assert.True(missing.Count == 0, $"FFmpeg {caps.Version} at {fx.Paths.Ffmpeg} can't produce: {string.Join(", ", missing)}");
        var missingPresets = FormatCatalog.All.SelectMany(f => f.Presets.Where(p => !caps.Supports(f, p)).Select(p => $"{f.Id}/{p.Label}")).ToList();
        Assert.Empty(missingPresets);
    }

    [Theory]
    [MemberData(nameof(FormatsBySource))]
    public async Task Converts_every_source_kind_to_every_format(string formatId, string source)
    {
        var output = await ConvertAsync(formatId, source, new ConversionOptions { Format = FormatCatalog.Get(formatId) });
        await AssertPlayable(output, FormatCatalog.Get(formatId));
    }

    [Theory]
    [MemberData(nameof(AllPresets))]
    public async Task Every_quality_preset_works(string formatId, int preset)
    {
        var f = FormatCatalog.Get(formatId);
        var output = await ConvertAsync(formatId, "stereo_cover.mp3", new ConversionOptions { Format = f, PresetIndex = preset }, $"p{preset}");
        await AssertPlayable(output, f);
        // Mono, low sample rate: catches bitrates an encoder rejects for small inputs.
        var mono = await ConvertAsync(formatId, "mono8k.ogg", new ConversionOptions { Format = f, PresetIndex = preset }, $"p{preset}");
        await AssertPlayable(mono, f);
    }

    [Theory]
    [InlineData("mp3")]
    [InlineData("aac")]
    [InlineData("opus")]
    [InlineData("flac")]
    public async Task Normalize_and_downmix_options_work(string formatId)
    {
        var f = FormatCatalog.Get(formatId);
        var output = await ConvertAsync(formatId, "surround51.flac",
            new ConversionOptions { Format = f, Normalize = true, Channels = 1, SampleRate = 48000 }, "norm");
        var info = await AssertPlayable(output, f);
        Assert.Equal(1, info.Channels);
        Assert.Equal(48000, info.SampleRate);
    }

    [Theory]
    [InlineData("mp3")]
    [InlineData("aac")]
    [InlineData("flac")]
    [InlineData("alac")]
    public async Task Keeps_cover_art_and_tags(string formatId)
    {
        var f = FormatCatalog.Get(formatId);
        var output = await ConvertAsync(formatId, "stereo_cover.mp3", new ConversionOptions { Format = f }, "cover");
        var info = await AssertPlayable(output, f);
        Assert.NotNull(info.CoverStreamIndex);
        var json = await RunProbeJson(output);
        Assert.Contains("TestTitle", json);
    }

    [Fact]
    public async Task Wav_matches_source_bit_depth()
    {
        var f = FormatCatalog.Get("wav");
        var from24 = await AssertPlayable(await ConvertAsync("wav", "surround51.flac", new ConversionOptions { Format = f }, "bd"), f);
        Assert.Equal("pcm_s24le", from24.Codec);
        var fromMp3 = await AssertPlayable(await ConvertAsync("wav", "stereo_cover.mp3", new ConversionOptions { Format = f }, "bd"), f);
        Assert.Equal("pcm_s16le", fromMp3.Codec);
        var fromFloat = await AssertPlayable(await ConvertAsync("wav", "float96k.wav", new ConversionOptions { Format = f }, "bd"), f);
        Assert.Equal("pcm_f32le", fromFloat.Codec);
    }

    [Fact]
    public async Task Cancel_leaves_no_files_behind()
    {
        var f = FormatCatalog.Get("flac");
        var outDir = Path.Combine(fx.Dir, "cancel");
        var output = Path.Combine(outDir, "x.flac");
        var info = await new MediaProber(fx.Paths.Ffprobe).ProbeAsync(fx.Sources["surround51.flac"]);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new AudioConverter(fx.Paths.Ffmpeg).ConvertAsync(fx.Sources["surround51.flac"], output, info, new ConversionOptions { Format = f }, null, cts.Token));
        Assert.Empty(Directory.EnumerateFiles(outDir));
    }

    private async Task<string> ConvertAsync(string formatId, string source, ConversionOptions options, string tag = "")
    {
        var src = fx.Sources[source];
        var outDir = Path.Combine(fx.Dir, "out", formatId);
        var output = Path.Combine(outDir, $"{Path.GetFileNameWithoutExtension(source)}{tag}.{options.Format.Extension}");
        var info = await new MediaProber(fx.Paths.Ffprobe).ProbeAsync(src);
        double last = 0;
        await new AudioConverter(fx.Paths.Ffmpeg).ConvertAsync(src, output, info, options, new SyncProgress(p => last = p));
        Assert.Equal(1.0, last);
        return output;
    }

    private async Task<MediaInfo> AssertPlayable(string path, AudioFormat format)
    {
        Assert.True(File.Exists(path), $"{path} missing");
        Assert.True(new FileInfo(path).Length > 0);
        var info = await new MediaProber(fx.Paths.Ffprobe).ProbeAsync(path);
        Assert.True(info.HasAudio, $"{format.Id}: no audio stream in output");
        Assert.True(info.Channels <= format.MaxChannels, $"{format.Id}: {info.Channels} channels");
        if (format.FixedChannels is int fixedCh) Assert.Equal(fixedCh, info.Channels);
        if (format.SampleRates is { } rates && info.SampleRate > 0) Assert.Contains(info.SampleRate, rates);
        return info;
    }

    private async Task<string> RunProbeJson(string path)
    {
        var psi = new ProcessStartInfo(fx.Paths.Ffprobe) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "-v", "error", "-print_format", "json", "-show_format", "-show_streams", path }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var json = await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        return json;
    }

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
