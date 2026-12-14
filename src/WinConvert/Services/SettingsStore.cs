using System.Text.Json;
using WinConvert.Core;

namespace WinConvert.Services;

public sealed class AppSettings
{
    public string FormatId { get; set; } = "mp3";
    public Dictionary<string, int> PresetByFormat { get; set; } = [];
    public int SampleRate { get; set; }
    public int Channels { get; set; }
    public bool Normalize { get; set; }
    public bool KeepMetadata { get; set; } = true;
    public bool KeepCoverArt { get; set; } = true;
    public bool UseCustomFolder { get; set; }
    public string? OutputFolder { get; set; }
    public bool PreserveFolderStructure { get; set; } = true;
    public ExistingFilePolicy ExistingFilePolicy { get; set; } = ExistingFilePolicy.Rename;
    public int ParallelJobs { get; set; }
    public string? NamePattern { get; set; }
    public bool RecycleOriginals { get; set; }
    public bool OpenFolderWhenDone { get; set; }
    public bool VideoMode { get; set; } = true;
    public WinConvert.Core.Video.VideoSettingsData? Video { get; set; }
    public string? VideoPresetName { get; set; }
    public int Theme { get; set; }
    public int Backdrop { get; set; }
}

public static class SettingsStore
{
    private static string FilePath => Path.Combine(AppDataFolder.Path, "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return new();
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
