using WinConvert.Core;

namespace WinConvert.Core.Tests;

public sealed class NamingAndPresetTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "WinConvertNaming", Guid.NewGuid().ToString("N"));

    public NamingAndPresetTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static Dictionary<string, string> Tags(params (string Key, string Value)[] pairs) =>
        pairs.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> Song = Tags(
        ("TITLE", "Blue: Part 2?"), ("artist", "The Band"), ("album", "Live/Loud"), ("track", "3/12"),
        ("disc", "1/2"), ("date", "2019-05-01"), ("genre", "Rock"), ("album_artist", "Various"));

    [Theory]
    [InlineData("{artist} - {title}", "The Band - Blue_ Part 2_")]
    [InlineData("{track:00} {title}", "03 Blue_ Part 2_")]
    [InlineData("{disc}-{track:000}", "1-003")]
    [InlineData("{year} {genre}", "2019 Rock")]
    [InlineData("{albumartist}\\{album}\\{track:00}", "Various\\Live-Loud\\03")]
    [InlineData("{artist}/{name}", "The Band\\song")]
    [InlineData("{{{title}}}", "{Blue_ Part 2_}")]
    [InlineData("{ARTIST}", "The Band")]
    public void Patterns_build_names_from_tags(string pattern, string expected)
    {
        Assert.Null(NamePattern.Validate(pattern));
        Assert.Equal(expected, NamePattern.Apply(pattern, @"C:\x\song.flac", Song));
    }

    [Fact]
    public void Missing_tag_falls_back_to_the_original_name()
    {
        Assert.Null(NamePattern.Apply("{track:00} {title}", @"C:\x\song.flac", Tags(("title", "Only title"))));
        var plan = OutputPlanner.TargetPath(
            Path.Combine(_dir, "song.wav"), null, FormatCatalog.Get("mp3"),
            new OutputSettings(null, false, ExistingFilePolicy.Rename, "{track} {title}"),
            new MediaInfo { Tags = Tags(("title", "x")) });
        Assert.Equal(Path.Combine(_dir, "song.mp3"), plan);
    }

    [Theory]
    [InlineData("{band}")]
    [InlineData("{title:00}")]
    [InlineData("{track:xx}")]
    [InlineData("{title")]
    [InlineData("title}")]
    [InlineData("..\\{title}")]
    public void Invalid_patterns_are_reported(string pattern) =>
        Assert.NotNull(NamePattern.Validate(pattern));

    [Fact]
    public void Patterns_can_not_escape_the_output_folder()
    {
        var tags = Tags(("artist", ".."), ("title", "C:\\Windows\\evil"));
        var result = NamePattern.Apply("{artist}\\{title}", "a.wav", tags);
        Assert.NotNull(result);
        Assert.DoesNotContain("..", result.Split(Path.DirectorySeparatorChar));
        Assert.False(Path.IsPathRooted(result));
    }

    [Fact]
    public void Pattern_folders_are_created_under_the_output_folder()
    {
        var src = Path.Combine(_dir, "in", "a.wav");
        Directory.CreateDirectory(Path.GetDirectoryName(src)!);
        File.WriteAllText(src, "x");
        var outDir = Path.Combine(_dir, "out");
        var info = new MediaInfo { Tags = Tags(("artist", "Artist"), ("album", "Album"), ("track", "7"), ("title", "Song")) };
        var path = OutputPlanner.Plan(src, null, FormatCatalog.Get("flac"),
            new OutputSettings(outDir, false, ExistingFilePolicy.Rename, "{artist}\\{album}\\{track:00} {title}"),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase), info);
        Assert.Equal(Path.Combine(outDir, "Artist", "Album", "07 Song.flac"), path);
    }

    [Fact]
    public void Probe_reads_format_and_stream_tags()
    {
        const string json = """
            {"streams":[{"index":0,"codec_type":"audio","codec_name":"flac","sample_rate":"44100","channels":2,
              "tags":{"TITLE":"Stream title","TRACKNUMBER":"4"}}],
             "format":{"format_name":"flac","duration":"10.0","tags":{"ARTIST":"Format artist","TITLE":"Format title"}}}
            """;
        var info = MediaProber.Parse(json);
        Assert.Equal("Format title", info.Tags["title"]);
        Assert.Equal("Format artist", info.Tags["artist"]);
        Assert.Equal("4", info.Tags["tracknumber"]);
        Assert.Equal("04 Format title", NamePattern.Apply("{track:00} {title}", "x.flac", info.Tags));
    }

    [Fact]
    public void Presets_round_trip_and_replace_by_name()
    {
        var store = new PresetStore(Path.Combine(_dir, "presets.json"));
        Assert.Empty(store.Load());
        store.Upsert(new SavedPreset { Name = "Phone", FormatId = "mp3", Quality = 5, Channels = 2, NamePattern = "{title}" });
        store.Upsert(new SavedPreset { Name = "Archive", FormatId = "flac" });
        store.Upsert(new SavedPreset { Name = "PHONE", FormatId = "opus", Normalize = true });

        var all = store.Load();
        Assert.Equal(["Archive", "PHONE"], all.Select(p => p.Name));
        Assert.Equal("opus", store.Find("phone")!.FormatId);
        Assert.True(store.Find("phone")!.Normalize);

        Assert.True(store.Delete("archive"));
        Assert.False(store.Delete("archive"));
        Assert.Single(store.Load());
    }

    [Fact]
    public void Presets_with_unknown_formats_or_bad_json_are_ignored()
    {
        var path = Path.Combine(_dir, "presets.json");
        File.WriteAllText(path, """[{"name":"Old","formatId":"nope"},{"name":"Ok","formatId":"flac"}]""");
        Assert.Equal("Ok", Assert.Single(new PresetStore(path).Load()).Name);
        File.WriteAllText(path, "not json");
        Assert.Empty(new PresetStore(path).Load());
    }

    [Fact]
    public void Recycle_refuses_drives_without_a_recycle_bin()
    {
        Assert.True(Originals.CanRecycle(Path.Combine(_dir, "a.wav")));
        Assert.False(Originals.CanRecycle(@"\\server\share\a.wav"));
    }
}
