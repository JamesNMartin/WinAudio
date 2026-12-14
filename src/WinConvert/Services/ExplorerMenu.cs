using Microsoft.Win32;

namespace WinConvert.Services;

public static class ExplorerMenu
{
    private const string VerbName = "WinConvert.Convert";
    private const string LegacyVerbName = "WinAudio.Convert";
    private const string Label = "Convert with WinConvert";

    private static readonly string[] Targets =
    [
        @"Software\Classes\SystemFileAssociations\audio\shell",
        @"Software\Classes\SystemFileAssociations\video\shell",
        @"Software\Classes\Directory\shell",
    ];

    private static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "WinConvert.exe");

    private static string Command => $"\"{ExePath}\" \"%1\"";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"{Targets[0]}\{VerbName}\command");
            return key?.GetValue(null) is string;
        }
    }

    public static void Enable()
    {
        foreach (var target in Targets)
        {
            using var verb = Registry.CurrentUser.CreateSubKey($@"{target}\{VerbName}");
            verb.SetValue(null, Label);
            verb.SetValue("Icon", $"\"{ExePath}\",0");
            verb.SetValue("MultiSelectModel", "Player");
            using var command = verb.CreateSubKey("command");
            command.SetValue(null, Command);
        }
    }

    public static void Disable()
    {
        foreach (var target in Targets)
            Registry.CurrentUser.DeleteSubKeyTree($@"{target}\{VerbName}", throwOnMissingSubKey: false);
    }

    public static void MigrateLegacy()
    {
        using var legacy = Registry.CurrentUser.OpenSubKey($@"{Targets[0]}\{LegacyVerbName}");
        if (legacy is null) return;
        foreach (var target in Targets)
            Registry.CurrentUser.DeleteSubKeyTree($@"{target}\{LegacyVerbName}", throwOnMissingSubKey: false);
        Enable();
    }

    public static void RefreshPathIfMoved()
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{Targets[0]}\{VerbName}\command");
        if (key?.GetValue(null) is string existing && !string.Equals(existing, Command, StringComparison.OrdinalIgnoreCase))
            Enable();
    }
}
