using WinConvert.Core;

namespace WinConvert.Core.Tests;

public sealed class PlanningTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "WinConvertPlan", Guid.NewGuid().ToString("N"));

    public PlanningTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static HashSet<string> NewSet() => new(StringComparer.OrdinalIgnoreCase);
    private string Touch(string rel)
    {
        var p = Path.Combine(_dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "x");
        return p;
    }

    [Fact]
    public void Same_name_sources_get_distinct_outputs()
    {
        var flac = FormatCatalog.Get("flac");
        var s = new OutputSettings(null, false, ExistingFilePolicy.Overwrite);
        var reserved = NewSet();
        var a = OutputPlanner.Plan(Touch("song.mp3"), null, flac, s, reserved);
        var b = OutputPlanner.Plan(Touch("song.wav"), null, flac, s, reserved);
        Assert.Equal(Path.Combine(_dir, "song.flac"), a);
        Assert.Equal(Path.Combine(_dir, "song (2).flac"), b);
    }

    [Fact]
    public void Never_overwrites_the_source()
    {
        var mp3 = FormatCatalog.Get("mp3");
        var src = Touch("track.mp3");
        var outPath = OutputPlanner.Plan(src, null, mp3, new OutputSettings(null, false, ExistingFilePolicy.Overwrite), NewSet());
        Assert.Equal(Path.Combine(_dir, "track (2).mp3"), outPath);
    }

    [Theory]
    [InlineData(ExistingFilePolicy.Skip, null)]
    [InlineData(ExistingFilePolicy.Overwrite, "a.flac")]
    [InlineData(ExistingFilePolicy.Rename, "a (2).flac")]
    public void Existing_file_policy(ExistingFilePolicy policy, string? expected)
    {
        Touch("a.flac");
        var result = OutputPlanner.Plan(Touch("a.wav"), null, FormatCatalog.Get("flac"), new OutputSettings(null, false, policy), NewSet());
        Assert.Equal(expected is null ? null : Path.Combine(_dir, expected), result);
    }

    [Fact]
    public void Preserves_folder_structure()
    {
        var root = Path.Combine(_dir, "Album");
        var src = Touch(@"Album\Disc 2\01.wav");
        var outDir = Path.Combine(_dir, "Out");
        var result = OutputPlanner.Plan(src, root, FormatCatalog.Get("mp3"), new OutputSettings(outDir, true, ExistingFilePolicy.Rename), NewSet());
        Assert.Equal(Path.Combine(outDir, "Album", "Disc 2", "01.mp3"), result);
    }

    [Theory]
    [InlineData("mp3", 0, 96000, 48000)]
    [InlineData("mp3", 0, 44100, null)]
    [InlineData("opus", 0, 44100, 48000)]
    [InlineData("ac3", 0, 22050, 32000)]
    [InlineData("flac", 0, 96000, null)]
    [InlineData("flac", 48000, 96000, 48000)]
    [InlineData("amrnb", 0, 44100, 8000)]
    public void Sample_rate_resolution(string formatId, int requested, int source, int? expected) =>
        Assert.Equal(expected, FfmpegCommandBuilder.ResolveSampleRate(FormatCatalog.Get(formatId), requested, source));

    [Theory]
    [InlineData("mp3", 0, 6, 2)]
    [InlineData("mp3", 0, 2, null)]
    [InlineData("flac", 1, 2, 1)]
    [InlineData("aptx", 0, 1, 2)]
    public void Channel_resolution(string formatId, int requested, int source, int? expected) =>
        Assert.Equal(expected, FfmpegCommandBuilder.ResolveChannels(FormatCatalog.Get(formatId), requested, source));

    [Fact]
    public void Format_ids_are_unique() =>
        Assert.Equal(FormatCatalog.All.Count, FormatCatalog.All.Select(f => f.Id).Distinct().Count());
}
