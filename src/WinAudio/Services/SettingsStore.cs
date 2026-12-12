using System.Text.Json;
using WinAudio.Core;

namespace WinAudio.Services;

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
    /// <summary>0 = follow Windows, 1 = light, 2 = dark.</summary>
    public int Theme { get; set; }
    /// <summary>0 = Acrylic, 1 = Mica, 2 = Mica Alt, 3 = solid.</summary>
    public int Backdrop { get; set; }
}

/// <summary>Saves settings as JSON under %LOCALAPPDATA%\WinAudio.</summary>
public static class SettingsStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinAudio", "settings.json");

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
