using WinConvert.Core;

namespace WinConvert.Core.Tests;

public sealed class QualityAdvisorTests
{
    private static MediaInfo Source(string codec, long? bitRate = null) =>
        new() { Codec = codec, AudioStreamIndex = 0, SampleRate = 44100, Channels = 2, AudioBitRate = bitRate };

    private static int Preset(string formatId, string labelStart) =>
        FormatCatalog.Get(formatId).Presets.ToList().FindIndex(p => p.Label.StartsWith(labelStart, StringComparison.Ordinal));

    [Fact]
    public void Lossy_to_lossless_is_flagged()
    {
        var advice = QualityAdvisor.Advise([Source("mp3", 128_000), Source("aac"), Source("flac")], FormatCatalog.Get("flac"), -1);
        Assert.NotNull(advice);
        Assert.Contains("2 of these files", advice);
        Assert.Contains("AAC, MP3", advice);
    }

    [Fact]
    public void Lossless_sources_are_never_flagged()
    {
        Assert.Null(QualityAdvisor.Advise([Source("flac"), Source("pcm_s24le")], FormatCatalog.Get("wav"), -1));
        Assert.Null(QualityAdvisor.Advise([Source("flac")], FormatCatalog.Get("mp3"), Preset("mp3", "320")));
    }

    [Fact]
    public void Lossy_to_a_higher_bitrate_is_flagged()
    {
        var mp3 = FormatCatalog.Get("mp3");
        var advice = QualityAdvisor.Advise([Source("mp3", 128_000)], mp3, Preset("mp3", "320"));
        Assert.NotNull(advice);
        Assert.Contains("128 kbps", advice);
        Assert.Contains("320", advice);
    }

    [Fact]
    public void Lossy_to_the_same_or_a_lower_bitrate_is_fine()
    {
        Assert.Null(QualityAdvisor.Advise([Source("mp3", 320_000)], FormatCatalog.Get("mp3"), Preset("mp3", "256")));
        Assert.Null(QualityAdvisor.Advise([Source("aac", 256_000)], FormatCatalog.Get("opus"), FormatCatalog.Get("opus").DefaultPreset));
        Assert.Null(QualityAdvisor.Advise([Source("mp3", 192_000)], FormatCatalog.Get("mp3"), Preset("mp3", "VBR V2")));
    }

    [Fact]
    public void Unknown_bitrates_are_not_guessed()
    {
        Assert.Null(QualityAdvisor.Advise([Source("vorbis")], FormatCatalog.Get("mp3"), Preset("mp3", "320")));
        Assert.Null(QualityAdvisor.TargetKbps(FormatCatalog.Get("flac"), 0));
        Assert.Equal(12.2, QualityAdvisor.TargetKbps(FormatCatalog.Get("amrnb"), 0));
        Assert.Equal(245, QualityAdvisor.TargetKbps(FormatCatalog.Get("mp3"), 0));
    }

    [Fact]
    public void Each_file_gets_its_own_reason()
    {
        var mp3 = FormatCatalog.Get("mp3");
        var high = Preset("mp3", "320");
        Assert.Equal("MP3 at ~128 kbps, so it won't sound better at ~320 kbps", QualityAdvisor.CheckFile(Source("mp3", 128_000), mp3, high));
        Assert.Null(QualityAdvisor.CheckFile(Source("mp3", 320_000), mp3, high));
        Assert.Null(QualityAdvisor.CheckFile(Source("flac"), FormatCatalog.Get("wav"), -1));
        Assert.Equal("Already compressed as AAC, so it won't sound better as FLAC",
            QualityAdvisor.CheckFile(Source("aac"), FormatCatalog.Get("flac"), -1));
    }

    [Fact]
    public void Adpcm_counts_as_lossy() => Assert.True(QualityAdvisor.IsLossy(Source("adpcm_ms")));
}
