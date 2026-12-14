using System.Diagnostics;
using System.Text.Json;
using WinConvert.Core;

namespace WinConvert.Core.Tests;

public sealed class CliTests(SourceFixture fx) : IClassFixture<SourceFixture>, IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "WinConvertCli", Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private sealed record Result(int Exit, string Out, string Err)
    {
        public JsonElement Json => JsonDocument.Parse(Out).RootElement;
    }

    private Result Run(params string[] args)
    {
        Directory.CreateDirectory(_dir);
        var psi = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "winconvert-cli.exe"))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = _dir,
        };
        psi.Environment["WINCONVERT_FFMPEG"] = Path.GetDirectoryName(fx.Paths.Ffmpeg);
        psi.Environment["WINCONVERT_PRESETS"] = Path.Combine(_dir, "presets.json");
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        Assert.True(p.WaitForExit(120_000), "winconvert-cli timed out");
        return new Result(p.ExitCode, stdout.Result, stderr.Result);
    }

    private string Out(string name) => Path.Combine(_dir, "out", name);

    [Fact]
    public void Formats_lists_the_catalog_as_json()
    {
        var r = Run("formats", "--json");
        Assert.Equal(0, r.Exit);
        var ids = r.Json.EnumerateArray().Select(f => f.GetProperty("id").GetString()).ToList();
        Assert.Contains("mp3", ids);
        Assert.Equal(FormatCatalog.All.Count, ids.Count);

        var mp3 = Run("formats", "mp3", "--json");
        Assert.Equal(0, mp3.Exit);
        Assert.Equal(FormatCatalog.Get("mp3").Presets.Count, mp3.Json.GetProperty("presets").GetArrayLength());
    }

    [Fact]
    public void Convert_writes_files_and_a_json_report()
    {
        var r = Run("convert", fx.Sources["stereo_cover.mp3"], fx.Sources["mono8k.ogg"], "-f", "flac", "-o", Path.Combine(_dir, "out"), "--json");
        Assert.True(r.Exit == 0, r.Err);
        Assert.Equal(2, r.Json.GetProperty("converted").GetInt32());
        foreach (var file in r.Json.GetProperty("files").EnumerateArray())
        {
            Assert.Equal("converted", file.GetProperty("status").GetString());
            Assert.True(File.Exists(file.GetProperty("output").GetString()));
        }
        Assert.True(File.Exists(Out("stereo_cover.flac")));
        Assert.Empty(Directory.GetFiles(Path.Combine(_dir, "out"), "*.partial"));
    }

    [Fact]
    public async Task Convert_names_files_from_tags_and_applies_options()
    {
        var r = Run("convert", fx.Sources["stereo_cover.mp3"], "-f", "mp3", "-q", "7", "-r", "22.05k", "-c", "mono",
            "-o", Path.Combine(_dir, "out"), "-n", "{artist}\\{artist} - {title}", "--no-cover");
        Assert.True(r.Exit == 0, r.Err);
        var output = Out(Path.Combine("TestArtist", "TestArtist - TestTitle.mp3"));
        Assert.True(File.Exists(output), r.Out + r.Err);
        var info = await new MediaProber(fx.Paths.Ffprobe).ProbeAsync(output);
        Assert.Equal(22050, info.SampleRate);
        Assert.Equal(1, info.Channels);
        Assert.Null(info.CoverStreamIndex);
        Assert.Equal("TestTitle", info.Tags["title"]);
    }

    [Fact]
    public void Existing_files_are_skipped_or_renamed()
    {
        var args = new[] { "convert", fx.Sources["mono8k.ogg"], "-f", "wav", "-o", Path.Combine(_dir, "out"), "--json" };
        Assert.Equal(0, Run(args).Exit);

        var skip = Run([.. args, "--if-exists", "skip"]);
        Assert.Equal(0, skip.Exit);
        Assert.Equal(1, skip.Json.GetProperty("skipped").GetInt32());

        var rename = Run(args);
        Assert.Equal(Out("mono8k (2).wav"), rename.Json.GetProperty("files")[0].GetProperty("output").GetString());
    }

    [Fact]
    public void Lossy_to_lossless_prints_a_note()
    {
        var text = Run("convert", fx.Sources["plain.mp3"], "-f", "flac", "-o", Path.Combine(_dir, "out"), "--dry-run");
        Assert.Equal(0, text.Exit);
        Assert.Contains("note: This file is already compressed (MP3)", text.Err);

        var json = Run("convert", fx.Sources["plain.mp3"], "-f", "flac", "-o", Path.Combine(_dir, "out"), "--dry-run", "--json");
        Assert.Contains("can't bring back", json.Json.GetProperty("note").GetString());
        Assert.StartsWith("Already compressed as MP3", json.Json.GetProperty("files")[0].GetProperty("qualityNote").GetString());

        var fine = Run("convert", fx.Sources["float96k.wav"], "-f", "flac", "-o", Path.Combine(_dir, "out"), "--dry-run", "--json");
        Assert.False(fine.Json.TryGetProperty("note", out _));
    }

    [Fact]
    public void Dry_run_converts_nothing()
    {
        var r = Run("convert", fx.Dir, "-f", "opus", "-o", Path.Combine(_dir, "out"), "--dry-run", "--json");
        Assert.Equal(0, r.Exit);
        Assert.True(r.Json.GetProperty("planned").GetInt32() >= 4);
        Assert.False(Directory.Exists(Path.Combine(_dir, "out")));
    }

    [Fact]
    public void Wildcards_select_matching_files()
    {
        var r = Run("convert", Path.Combine(fx.Dir, "*.mp3"), "-f", "aiff", "-o", Path.Combine(_dir, "out"), "--json");
        Assert.Equal(0, r.Exit);
        var inputs = r.Json.GetProperty("files").EnumerateArray().Select(f => Path.GetFileName(f.GetProperty("input").GetString())).ToList();
        Assert.Equal(["plain.mp3", "stereo_cover.mp3"], inputs.Order());
    }

    [Fact]
    public void Saved_presets_are_used_and_options_override_them()
    {
        new PresetStore(Path.Combine(_dir, "presets.json")).Upsert(
            new SavedPreset { Name = "Small", FormatId = "mp3", Quality = 8, Channels = 1, NamePattern = "{title} small" });
        var list = Run("presets", "--json");
        Assert.Equal("Small", list.Json.GetProperty("saved")[0].GetProperty("name").GetString());
        Assert.Contains(list.Json.GetProperty("builtIn").EnumerateArray(), p => p.GetProperty("name").GetString() == "Fast 1080p");

        var r = Run("convert", fx.Sources["stereo_cover.mp3"], "-p", "small", "-c", "stereo", "-o", Path.Combine(_dir, "out"));
        Assert.True(r.Exit == 0, r.Err);
        Assert.True(File.Exists(Out("TestTitle small.mp3")), r.Out + r.Err);
    }

    [Fact]
    public void Unreadable_files_fail_with_exit_code_1()
    {
        Directory.CreateDirectory(_dir);
        var bad = Path.Combine(_dir, "broken.wav");
        File.WriteAllText(bad, "not audio");
        var r = Run("convert", bad, fx.Sources["mono8k.ogg"], "-f", "flac", "-o", Path.Combine(_dir, "out"), "--json");
        Assert.Equal(1, r.Exit);
        Assert.Equal(1, r.Json.GetProperty("converted").GetInt32());
        Assert.Equal(1, r.Json.GetProperty("failed").GetInt32());
    }

    [Theory]
    [InlineData("convert", "x.wav", "-f", "mp3")]
    [InlineData("convert", "{0}", "-f", "nope")]
    [InlineData("convert", "{0}")]
    [InlineData("convert", "{0}", "-f", "mp3", "-q", "99")]
    [InlineData("convert", "{0}", "-f", "mp3", "-n", "{band}")]
    [InlineData("convert", "{0}", "-f", "mp3", "--if-exists", "maybe")]
    [InlineData("convert", "{0}", "-f", "mp3", "--keep-structure")]
    [InlineData("convert", "{0}", "-f", "mp3", "--bogus")]
    [InlineData("convert", "{0}", "-p", "missing")]
    [InlineData("frobnicate")]
    public void Usage_errors_exit_with_code_2(params string[] args)
    {
        var r = Run(args.Select(a => a == "{0}" ? fx.Sources["plain.mp3"] : a).ToArray());
        Assert.Equal(2, r.Exit);
        Assert.Contains("winconvert-cli:", r.Err);
    }

    [Fact]
    public void Probe_reports_tags_as_json()
    {
        var r = Run("probe", fx.Sources["stereo_cover.mp3"], "--json");
        Assert.Equal(0, r.Exit);
        var file = r.Json[0];
        Assert.True(file.GetProperty("hasCoverArt").GetBoolean());
        Assert.Equal("TestArtist", file.GetProperty("tags").GetProperty("artist").GetString());
    }

    [Fact]
    public void Help_and_version_work()
    {
        Assert.Contains("convert", Run("help").Out);
        Assert.Contains("--if-exists", Run("convert", "--help").Out);
        Assert.Matches(@"winconvert-cli \d+\.\d+", Run("--version").Out);
    }
}
