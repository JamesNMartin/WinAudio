using System.Diagnostics;
using WinConvert.Core;
using WinConvert.Core.Video;

namespace WinConvert.Core.Tests;

public sealed class VideoFixture : IDisposable
{
    public FfmpegLocator.FfmpegPaths Paths { get; }
    public FfmpegLocator.FfmpegPaths Tool { get; }
    public string Dir { get; } = Path.Combine(Path.GetTempPath(), "WinConvertVideo", Guid.NewGuid().ToString("N"), "it's [a] test, folder");
    public Dictionary<string, string> Sources { get; } = [];
    public IReadOnlySet<string> Working { get; }

    public VideoFixture()
    {
        Tool = FfmpegLocator.Find(includeAppFolder: false) ?? throw new InvalidOperationException("FFmpeg not found; install it to run these tests.");
        var underTest = Environment.GetEnvironmentVariable("WINCONVERT_TEST_FFMPEG");
        Paths = string.IsNullOrWhiteSpace(underTest) ? Tool : FfmpegLocator.Find(underTest) ?? throw new InvalidOperationException($"No FFmpeg in {underTest}.");
        Directory.CreateDirectory(Dir);

        File.WriteAllText(Path.Combine(Dir, "subs.srt"), "1\n00:00:00,500 --> 00:00:03,000\nHello [world], it's: a test\n\n2\n00:00:03,500 --> 00:00:06,000\nSecond line\n");
        File.WriteAllText(Path.Combine(Dir, "chapters.txt"), ";FFMETADATA1\n[CHAPTER]\nTIMEBASE=1/1000\nSTART=0\nEND=3000\ntitle=One\n[CHAPTER]\nTIMEBASE=1/1000\nSTART=3000\nEND=6000\ntitle=Two\n");

        Make("movie.mkv",
            "-f lavfi -i testsrc2=s=640x360:r=25:d=6 -f lavfi -i sine=f=440:sample_rate=48000:d=6 -f lavfi -i sine=f=660:sample_rate=48000:d=6 " +
            $"-i {Q("subs.srt")} -i {Q("chapters.txt")} " +
            "-map 0:v -map 1:a -map 2:a -map 3:s -map_metadata 4 -map_chapters 4 " +
            "-vf pad=640:360:0:0,drawbox=x=0:y=0:w=640:h=40:color=black:t=fill,drawbox=x=0:y=320:w=640:h=40:color=black:t=fill " +
            "-c:v libx264 -preset ultrafast -crf 20 -c:a aac -ac:a:1 6 -c:s srt " +
            "-metadata:s:a:0 language=eng -metadata:s:a:1 language=jpn -metadata:s:s:0 language=eng -metadata title=TestMovie");
        Make("interlaced.mp4",
            "-f lavfi -i testsrc2=s=720x480:r=30000/1001:d=3 -f lavfi -i sine=d=3 -vf tinterlace=interleave_top,setfield=tff " +
            "-c:v libx264 -preset ultrafast -flags +ilme+ildct -x264-params tff=1 -c:a aac");
        Make("hdr.mkv",
            "-f lavfi -i testsrc2=s=640x360:r=24:d=2 -vf format=yuv420p10le,setparams=color_primaries=bt2020:color_trc=smpte2084:colorspace=bt2020nc " +
            "-c:v libx265 -preset ultrafast -x265-params log-level=error -an");
        File.Copy(Path.Combine(Dir, "subs.srt"), Path.Combine(Dir, "movie.en.srt"));

        var caps = FfmpegCapabilities.ReadAsync(Paths.Ffmpeg).GetAwaiter().GetResult();
        Working = EncoderProbe.DetectAsync(Paths.Ffmpeg, caps).GetAwaiter().GetResult();
    }

    private static string Q(string name) => $"\"{name}\"";

    private void Make(string name, string args)
    {
        var psi = new ProcessStartInfo(Tool.Ffmpeg) { RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Dir };
        foreach (var a in SplitArgs("-hide_banner -loglevel error -y " + args)) psi.ArgumentList.Add(a);
        psi.ArgumentList.Add(Path.Combine(Dir, name));
        using var p = Process.Start(psi)!;
        var err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"Could not create {name}: {err}");
        Sources[name] = Path.Combine(Dir, name);
    }

    private static IEnumerable<string> SplitArgs(string s)
    {
        var cur = new System.Text.StringBuilder();
        var quoted = false;
        foreach (var c in s)
        {
            if (c == '"') { quoted = !quoted; continue; }
            if (c == ' ' && !quoted)
            {
                if (cur.Length > 0) { yield return cur.ToString(); cur.Clear(); }
                continue;
            }
            cur.Append(c);
        }
        if (cur.Length > 0) yield return cur.ToString();
    }

    public void Dispose()
    {
        try { Directory.Delete(Path.GetDirectoryName(Dir)!, true); } catch { }
    }
}

public sealed class VideoTests(VideoFixture fx) : IClassFixture<VideoFixture>, IDisposable
{
    private readonly string _out = Path.Combine(Path.GetTempPath(), "WinConvertVideoOut", Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_out, true); } catch { } }

    private Task<MediaInfo> Probe(string path) => new MediaProber(fx.Paths.Ffprobe).ProbeAsync(path);

    private async Task<MediaInfo> Convert(string source, VideoOptions o, string name, EncoderPreference pref = EncoderPreference.Cpu)
    {
        Directory.CreateDirectory(_out);
        var info = await Probe(fx.Sources[source]);
        var output = Path.Combine(_out, name);
        var encoder = VideoCatalog.ResolveEncoder(o.Codec, o.Encoder == EncoderPreference.Auto ? pref : o.Encoder, fx.Working);
        await new VideoConverter(fx.Paths.Ffmpeg).ConvertAsync(fx.Sources[source], output, info, o, encoder);
        Assert.True(File.Exists(output));
        Assert.Empty(Directory.GetFiles(_out, "*.partial"));
        return await Probe(output);
    }

    private static VideoOptions Opts(string container, VideoCodec codec) => new()
    {
        Container = VideoCatalog.FindContainer(container)!, Codec = codec, Speed = 1, Quality = 30, HardwareDecoding = false,
    };

    [Fact]
    public async Task Probe_reads_video_tracks_languages_and_chapters()
    {
        var info = await Probe(fx.Sources["movie.mkv"]);
        Assert.NotNull(info.Video);
        Assert.Equal(640, info.Video!.Width);
        Assert.Equal(25, info.Video.FrameRate, 1);
        Assert.Equal(["eng", "jpn"], info.AudioTracks.Select(t => t.Language));
        Assert.Equal(6, info.AudioTracks[1].Channels);
        Assert.Equal("subrip", Assert.Single(info.SubtitleTracks).Codec);
        Assert.Equal(2, info.ChapterCount);

        var hdr = await Probe(fx.Sources["hdr.mkv"]);
        Assert.True(hdr.Video!.IsHdr);
        Assert.Equal(10, hdr.Video.BitDepth);
        Assert.True((await Probe(fx.Sources["interlaced.mp4"])).Video!.Interlaced);
    }

    public static TheoryData<string, VideoCodec, string> CpuCombos() => new()
    {
        { "mp4", VideoCodec.H264, "h264" },
        { "mp4", VideoCodec.Hevc, "hevc" },
        { "mp4", VideoCodec.Av1, "av1" },
        { "mkv", VideoCodec.Vp9, "vp9" },
        { "webm", VideoCodec.Vp9, "vp9" },
        { "webm", VideoCodec.Av1, "av1" },
        { "mov", VideoCodec.ProRes, "prores" },
        { "mkv", VideoCodec.Ffv1, "ffv1" },
    };

    [Theory]
    [MemberData(nameof(CpuCombos))]
    public async Task Every_container_and_cpu_codec_converts(string container, VideoCodec codec, string expected)
    {
        var o = Opts(container, codec) with { MaxHeight = 360 };
        var info = await Convert("movie.mkv", o, $"out.{codec}.{VideoCatalog.FindContainer(container)!.Extension}");
        Assert.Equal(expected, info.Video!.Codec);
        Assert.InRange(info.Duration!.Value.TotalSeconds, 5.5, 6.5);
        Assert.NotEmpty(info.AudioTracks);
    }

    [Theory]
    [InlineData("h264_nvenc", VideoCodec.H264)]
    [InlineData("hevc_nvenc", VideoCodec.Hevc)]
    [InlineData("av1_nvenc", VideoCodec.Av1)]
    [InlineData("h264_amf", VideoCodec.H264)]
    [InlineData("hevc_qsv", VideoCodec.Hevc)]
    public async Task Gpu_encoders_work_when_present(string encoderName, VideoCodec codec)
    {
        if (!fx.Working.Contains(encoderName)) return;
        var e = VideoCatalog.Encoders.First(x => x.FfmpegName == encoderName);
        var pref = e.Vendor switch { EncoderVendor.Nvidia => EncoderPreference.Nvidia, EncoderVendor.Amd => EncoderPreference.Amd, _ => EncoderPreference.Intel };
        var info = await Convert("movie.mkv", Opts("mkv", codec) with { Encoder = pref, HardwareDecoding = true }, $"gpu.{encoderName}.mkv");
        Assert.Equal(codec switch { VideoCodec.H264 => "h264", VideoCodec.Hevc => "hevc", _ => "av1" }, info.Video!.Codec);
    }

    [Fact]
    public async Task Scales_down_but_never_up_and_keeps_aspect()
    {
        var down = await Convert("movie.mkv", Opts("mp4", VideoCodec.H264) with { MaxHeight = 240 }, "down.mp4");
        Assert.Equal((426, 240), (down.Video!.Width, down.Video.Height));
        var same = await Convert("movie.mkv", Opts("mp4", VideoCodec.H264) with { MaxHeight = 1080 }, "noup.mp4");
        Assert.Equal((640, 360), (same.Video!.Width, same.Video.Height));
        var up = await Convert("movie.mkv", Opts("mp4", VideoCodec.H264) with { MaxHeight = 720, AllowUpscale = true }, "up.mp4");
        Assert.Equal((1280, 720), (up.Video!.Width, up.Video.Height));
    }

    [Fact]
    public async Task Auto_crop_removes_black_bars()
    {
        var info = await Probe(fx.Sources["movie.mkv"]);
        var crop = await new VideoConverter(fx.Paths.Ffmpeg).DetectCropAsync(fx.Sources["movie.mkv"], info);
        Assert.InRange(crop.Top, 38, 42);
        Assert.InRange(crop.Bottom, 38, 42);
        Assert.Equal(0, crop.Left);
        var cropped = await Convert("movie.mkv", Opts("mp4", VideoCodec.H264) with { Crop = CropMode.Auto }, "crop.mp4");
        Assert.InRange(cropped.Video!.Height, 276, 284);
    }

    [Fact]
    public async Task Rotation_and_frame_rate_apply()
    {
        var info = await Convert("movie.mkv", Opts("mp4", VideoCodec.H264) with
        {
            Transform = Transform.Rotate90, FrameRateMode = FrameRateMode.Constant, FrameRate = 15,
        }, "rot.mp4");
        Assert.Equal((360, 640), (info.Video!.Width, info.Video.Height));
        Assert.Equal(15, info.Video.FrameRate, 1);
    }

    [Fact]
    public async Task Deinterlaces_interlaced_sources()
    {
        var info = await Convert("interlaced.mp4", Opts("mp4", VideoCodec.H264) with { Deinterlace = DeinterlaceMode.Auto, Denoise = FilterStrength.Light, Sharpen = FilterStrength.Light, Deblock = true, Grayscale = true }, "deint.mp4");
        Assert.False(info.Video!.Interlaced);
    }

    [Fact]
    public async Task Hdr_is_kept_or_tone_mapped()
    {
        var kept = await Convert("hdr.mkv", Opts("mkv", VideoCodec.Hevc), "hdr-keep.mkv");
        Assert.Equal("smpte2084", kept.Video!.ColorTransfer);
        Assert.Equal(10, kept.Video.BitDepth);

        var sdr = await Convert("hdr.mkv", Opts("mp4", VideoCodec.H264), "hdr-sdr.mp4");
        Assert.Equal("bt709", sdr.Video!.ColorTransfer);
        Assert.Equal("yuv420p", sdr.Video.PixelFormat);
    }

    [Fact]
    public async Task Tracks_are_selected_by_language_and_passed_through()
    {
        var o = Opts("mkv", VideoCodec.H264) with { AudioTracks = TrackSelection.Languages, AudioLanguages = "ja", Subtitles = TrackSelection.All };
        var info = await Convert("movie.mkv", o, "jpn.mkv");
        var track = Assert.Single(info.AudioTracks);
        Assert.Equal("jpn", track.Language);
        Assert.Equal("aac", track.Codec);
        Assert.Equal(2, info.SubtitleTracks.Count);
        Assert.Equal(2, info.ChapterCount);
        Assert.Equal("TestMovie", info.Tags["title"]);
    }

    [Fact]
    public async Task Mp4_gets_mov_text_subtitles_and_mixdown()
    {
        var o = Opts("mp4", VideoCodec.H264) with { AudioTracks = TrackSelection.All, Mixdown = Mixdown.Stereo, AudioCodec = AudioCodecChoice.Aac, IncludeSubtitleFiles = false };
        var info = await Convert("movie.mkv", o, "subs.mp4");
        Assert.All(info.AudioTracks, t => Assert.Equal(2, t.Channels));
        Assert.Equal("mov_text", Assert.Single(info.SubtitleTracks).Codec);
    }

    [Fact]
    public async Task Burned_subtitles_leave_no_subtitle_track()
    {
        var o = Opts("mp4", VideoCodec.H264) with { BurnIn = BurnIn.First, Subtitles = TrackSelection.First, IncludeSubtitleFiles = false };
        var info = await Convert("movie.mkv", o, "burn.mp4");
        Assert.Empty(info.SubtitleTracks);

        var external = await Convert("movie.mkv", o with { IncludeSubtitleFiles = true, Subtitles = TrackSelection.Languages, SubtitleLanguages = "en", Start = TimeSpan.FromSeconds(1) }, "burn-ext.mp4");
        Assert.InRange(external.Duration!.Value.TotalSeconds, 4.5, 5.5);
    }

    [Fact]
    public async Task Opus_audio_handles_surround()
    {
        var info = await Convert("movie.mkv", Opts("webm", VideoCodec.Vp9) with { AudioTracks = TrackSelection.All }, "opus.webm");
        Assert.All(info.AudioTracks, t => Assert.Equal("opus", t.Codec));
        Assert.Equal(6, info.AudioTracks[1].Channels);
    }

    [Fact]
    public async Task Target_size_and_two_pass_hit_the_size()
    {
        var o = Opts("mp4", VideoCodec.H264) with { RateControl = RateControl.TargetSize, TargetSizeMb = 0.5, TwoPass = true, AudioBitrateKbps = 64 };
        await Convert("movie.mkv", o, "size.mp4");
        var size = new FileInfo(Path.Combine(_out, "size.mp4")).Length / 1024.0 / 1024.0;
        Assert.InRange(size, 0.25, 0.6);
        var x265 = await Convert("movie.mkv", Opts("mkv", VideoCodec.Hevc) with { RateControl = RateControl.AverageBitrate, BitrateKbps = 400, TwoPass = true }, "x265-2pass.mkv");
        Assert.Equal("hevc", x265.Video!.Codec);
    }

    [Fact]
    public async Task Trimming_and_remuxing_work()
    {
        var trimmed = await Convert("movie.mkv", Opts("mp4", VideoCodec.H264) with { Start = TimeSpan.FromSeconds(2), End = TimeSpan.FromSeconds(4) }, "trim.mp4");
        Assert.InRange(trimmed.Duration!.Value.TotalSeconds, 1.8, 2.3);
        var remux = await Convert("movie.mkv", Opts("mp4", VideoCodec.Copy), "remux.mp4");
        Assert.Equal("h264", remux.Video!.Codec);
        Assert.Equal(640, remux.Video.Width);
    }

    [Fact]
    public async Task Preview_renders_a_png()
    {
        var info = await Probe(fx.Sources["movie.mkv"]);
        Directory.CreateDirectory(_out);
        var png = Path.Combine(_out, "preview.png");
        var o = Opts("mp4", VideoCodec.H264) with { Crop = CropMode.Auto, BurnIn = BurnIn.First, Subtitles = TrackSelection.First, MaxHeight = 240 };
        var e = VideoCatalog.ResolveEncoder(VideoCodec.H264, EncoderPreference.Cpu, fx.Working);
        await new VideoConverter(fx.Paths.Ffmpeg).RenderPreviewAsync(fx.Sources["movie.mkv"], info, o, e, 2, png);
        var bytes = File.ReadAllBytes(png);
        Assert.Equal(0x89, bytes[0]);
        Assert.True(bytes.Length > 1000);
    }

    [Fact]
    public void Filter_values_are_escaped_for_ffmpeg()
    {
        Assert.Equal(@"C\\:/a b/it\\\'s [x]\,y.srt".Replace("[", @"\[").Replace("]", @"\]"),
            VideoCommandBuilder.EscapeFilterValue("C:/a b/it's [x],y.srt"));
    }

    [Fact]
    public void Built_in_presets_are_valid()
    {
        foreach (var p in VideoPresets.All)
        {
            Assert.Contains(p.Options.Codec, p.Options.Container.Codecs);
            Assert.True(VideoCatalog.ResolveEncoder(p.Options.Codec, EncoderPreference.Cpu, fx.Working) is not null || p.Options.Codec == VideoCodec.Copy, p.Name);
        }
    }
}

public sealed class CliVideoTests(VideoFixture fx) : IClassFixture<VideoFixture>, IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "WinConvertCliVideo", Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private (int Exit, string Out, string Err) Run(params string[] args)
    {
        Directory.CreateDirectory(_dir);
        var psi = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "winconvert-cli.exe"))
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = _dir,
        };
        psi.Environment["WINCONVERT_FFMPEG"] = Path.GetDirectoryName(fx.Paths.Ffmpeg);
        psi.Environment["WINCONVERT_PRESETS"] = Path.Combine(_dir, "presets.json");
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        Assert.True(p.WaitForExit(180_000));
        return (p.ExitCode, stdout.Result, stderr.Result);
    }

    private static System.Text.Json.JsonElement Json(string s) => System.Text.Json.JsonDocument.Parse(s).RootElement;
    private Task<MediaInfo> Probe(string path) => new MediaProber(fx.Paths.Ffprobe).ProbeAsync(path);

    [Fact]
    public async Task Converts_video_with_options()
    {
        var r = Run("convert", fx.Sources["movie.mkv"], "-f", "mkv", "--vcodec", "h265", "-e", "cpu", "--rf", "30", "--speed", "1",
            "--res", "240", "--crop", "auto", "--audio", "jpn", "--subs", "none", "-o", Path.Combine(_dir, "out"), "--json");
        Assert.True(r.Exit == 0, r.Err);
        var output = Json(r.Out).GetProperty("files")[0].GetProperty("output").GetString()!;
        var info = await Probe(output);
        Assert.Equal("hevc", info.Video!.Codec);
        Assert.Equal((426, 186), (info.Video.Width, info.Video.Height));
        Assert.Equal("jpn", Assert.Single(info.AudioTracks).Language);
        Assert.Empty(info.SubtitleTracks);
    }

    [Fact]
    public async Task Built_in_presets_and_audio_only_work()
    {
        var r = Run("convert", fx.Sources["movie.mkv"], "-p", "Fast 480p", "-e", "cpu", "-o", Path.Combine(_dir, "out"), "--json");
        Assert.True(r.Exit == 0, r.Err);
        var info = await Probe(Json(r.Out).GetProperty("files")[0].GetProperty("output").GetString()!);
        Assert.Equal("h264", info.Video!.Codec);
        Assert.Equal("mp4", Json(r.Out).GetProperty("format").GetString());

        var audio = Run("convert", fx.Sources["movie.mkv"], "-f", "webm", "--audio-only", "-o", Path.Combine(_dir, "a"), "--json");
        Assert.True(audio.Exit == 0, audio.Err);
        var a = await Probe(Json(audio.Out).GetProperty("files")[0].GetProperty("output").GetString()!);
        Assert.False(a.HasVideo);
        Assert.Equal("opus", a.Codec);
    }

    [Fact]
    public void Trim_target_size_and_dry_run()
    {
        var r = Run("convert", fx.Sources["movie.mkv"], "-f", "mp4", "-e", "cpu", "--start", "1", "--end", "0:04", "--target-size", "0.3MB",
            "--two-pass", "--dry-run", "-o", Path.Combine(_dir, "out"), "--json");
        Assert.Equal(0, r.Exit);
        Assert.Equal(1, Json(r.Out).GetProperty("planned").GetInt32());
        Assert.False(Directory.Exists(Path.Combine(_dir, "out")));
    }

    [Fact]
    public void Encoders_lists_cpu_encoders_as_working()
    {
        var r = Run("encoders", "--json");
        Assert.Equal(0, r.Exit);
        Assert.Contains(Json(r.Out).GetProperty("encoders").EnumerateArray(), e => e.GetProperty("ffmpeg").GetString() == "libx264" && e.GetProperty("works").GetBoolean());
    }

    [Theory]
    [InlineData("--vcodec", "prores")]
    [InlineData("--crop", "1:2")]
    [InlineData("--rf", "99")]
    [InlineData("--encoder", "voodoo")]
    [InlineData("--acodec", "flac")]
    public void Bad_video_options_exit_with_code_2(string option, string value)
    {
        var r = Run("convert", fx.Sources["movie.mkv"], "-f", "webm", option, value);
        Assert.Equal(2, r.Exit);
    }

    [Fact]
    public void Videos_without_audio_convert()
    {
        var r = Run("convert", fx.Sources["hdr.mkv"], "-f", "mp4", "-e", "cpu", "--speed", "1", "-o", Path.Combine(_dir, "out"), "--json");
        Assert.Equal(0, r.Exit);
    }
}

public sealed class RtxVsrTests(VideoFixture fx) : IClassFixture<VideoFixture>, IDisposable
{
    private readonly string _out = Path.Combine(Path.GetTempPath(), "WinConvertVsr", Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_out, true); } catch { } }

    private static VideoOptions Opts(Upscaler upscaler, int maxHeight, bool allowUpscale) => new()
    {
        Container = VideoCatalog.FindContainer("mp4")!, Codec = VideoCodec.H264, Speed = 1, HardwareDecoding = false,
        MaxHeight = maxHeight, AllowUpscale = allowUpscale, Upscaler = upscaler,
    };

    [Fact]
    public async Task Vsr_is_only_used_when_making_videos_bigger()
    {
        var info = await new MediaProber(fx.Paths.Ffprobe).ProbeAsync(fx.Sources["movie.mkv"]);
        VideoJob Job(VideoOptions o) => new() { Input = "in", Output = "out", Info = info, Options = o };
        Assert.True(VideoCommandBuilder.UsesRtxVsr(Job(Opts(Upscaler.RtxVsr, 1080, true))));
        Assert.False(VideoCommandBuilder.UsesRtxVsr(Job(Opts(Upscaler.RtxVsr, 240, true))));
        Assert.False(VideoCommandBuilder.UsesRtxVsr(Job(Opts(Upscaler.RtxVsr, 1080, false))));
        Assert.False(VideoCommandBuilder.UsesRtxVsr(Job(Opts(Upscaler.Standard, 1080, true))));

        var args = VideoCommandBuilder.Build(Job(Opts(Upscaler.RtxVsr, 720, true)) with { Encoder = VideoCatalog.Encoders.First(e => e.FfmpegName == "libx264") });
        Assert.Contains("-init_hw_device", args);
        Assert.Contains(args, a => a.Contains("scale_d3d11=width=1280:height=720:format=nv12:mode=nvidia", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Vsr_upscales_when_the_driver_supports_it()
    {
        var status = await RtxVsr.CheckAsync(fx.Paths.Ffmpeg, fx.Working.Contains("h264_nvenc"));
        Assert.NotEqual(RtxVsrStatus.Checking, status);
        if (status != RtxVsrStatus.Available) return;

        Directory.CreateDirectory(_out);
        var info = await new MediaProber(fx.Paths.Ffprobe).ProbeAsync(fx.Sources["movie.mkv"]);
        var encoder = VideoCatalog.ResolveEncoder(VideoCodec.H264, EncoderPreference.Cpu, fx.Working);
        var converter = new VideoConverter(fx.Paths.Ffmpeg);
        var rtx = Path.Combine(_out, "rtx.mp4");
        await converter.ConvertAsync(fx.Sources["movie.mkv"], rtx, info, Opts(Upscaler.RtxVsr, 720, true), encoder);
        var result = await new MediaProber(fx.Paths.Ffprobe).ProbeAsync(rtx);
        Assert.Equal((1280, 720), (result.Video!.Width, result.Video.Height));

        var png = Path.Combine(_out, "preview.png");
        await converter.RenderPreviewAsync(fx.Sources["movie.mkv"], info, Opts(Upscaler.RtxVsr, 720, true), encoder, 2, png);
        Assert.True(new FileInfo(png).Length > 1000);
    }
}
