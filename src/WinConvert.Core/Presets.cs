using System.Text.Json;

namespace WinConvert.Core;

public sealed record SavedPreset
{
    public required string Name { get; init; }
    public string FormatId { get; init; } = "mp3";
    public Video.VideoSettingsData? Video { get; init; }
    public bool IsVideo => Video is not null;
    public int Quality { get; init; } = -1;
    public int SampleRate { get; init; }
    public int Channels { get; init; }
    public bool Normalize { get; init; }
    public bool KeepMetadata { get; init; } = true;
    public bool KeepCoverArt { get; init; } = true;
    public string? NamePattern { get; init; }

    public ConversionOptions ToOptions(AudioFormat format) => new()
    {
        Format = format,
        PresetIndex = Quality,
        SampleRate = SampleRate,
        Channels = Channels,
        Normalize = Normalize,
        KeepMetadata = KeepMetadata,
        KeepCoverArt = KeepCoverArt,
    };
}

public sealed class PresetStore(string? filePath = null)
{
    public static string DefaultPath => Path.Combine(AppDataFolder.Path, "presets.json");

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string FilePath { get; } = string.IsNullOrWhiteSpace(filePath) ? DefaultPath : filePath;

    public List<SavedPreset> Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return (JsonSerializer.Deserialize<List<SavedPreset>>(File.ReadAllText(FilePath), Json) ?? [])
                    .Where(p => !string.IsNullOrWhiteSpace(p.Name) && (p.IsVideo || FormatCatalog.All.Any(f => f.Id == p.FormatId)))
                    .ToList();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return [];
    }

    public SavedPreset? Find(string name) =>
        Load().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    public void Save(IEnumerable<SavedPreset> presets)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(presets.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList(), Json));
        File.Move(temp, FilePath, overwrite: true);
    }

    public void Upsert(SavedPreset preset)
    {
        var all = Load().Where(p => !string.Equals(p.Name, preset.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        all.Add(preset);
        Save(all);
    }

    public bool Delete(string name)
    {
        var all = Load();
        var removed = all.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (removed > 0) Save(all);
        return removed > 0;
    }
}

public static class AppDataFolder
{
    private static readonly Lazy<string> Folder = new(Prepare);

    public static string Path => Folder.Value;

    private static string Prepare()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var folder = System.IO.Path.Combine(local, "WinConvert");
        var legacy = System.IO.Path.Combine(local, "WinAudio");
        try
        {
            if (!Directory.Exists(folder) && Directory.Exists(legacy))
            {
                Directory.CreateDirectory(folder);
                foreach (var name in new[] { "settings.json", "presets.json" })
                {
                    var from = System.IO.Path.Combine(legacy, name);
                    if (File.Exists(from)) File.Copy(from, System.IO.Path.Combine(folder, name));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return folder;
    }
}

public static partial class Originals
{
    public static bool CanRecycle(string path)
    {
        if (!OperatingSystem.IsWindows()) return false;
        var root = Path.GetPathRoot(Path.GetFullPath(path));
        if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal)) return false;
        try { return new DriveInfo(root).DriveType == DriveType.Fixed; }
        catch (ArgumentException) { return false; }
    }

    public static void MoveToRecycleBin(string path)
    {
        if (!CanRecycle(path))
            throw new IOException("This drive has no Recycle Bin, so the original was kept.");
        var op = new ShFileOpStruct
        {
            wFunc = FoDelete,
            pFrom = Path.GetFullPath(path) + "\0\0",
            fFlags = FofSilent | FofNoConfirmation | FofAllowUndo | FofNoErrorUi | FofWantNukeWarning,
        };
        var result = SHFileOperationW(ref op);
        if (result != 0 || op.fAnyOperationsAborted || File.Exists(path))
            throw new IOException($"Couldn't move the original to the Recycle Bin (error {result}).");
    }

    private const uint FoDelete = 3;
    private const ushort FofSilent = 0x4, FofNoConfirmation = 0x10, FofAllowUndo = 0x40, FofNoErrorUi = 0x400, FofWantNukeWarning = 0x4000;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private struct ShFileOpStruct
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SHFileOperationW(ref ShFileOpStruct op);
}
