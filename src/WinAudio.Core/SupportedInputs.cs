namespace WinAudio.Core;

/// <summary>File types the app accepts as input. FFmpeg decodes all of these.</summary>
public static class SupportedInputs
{
    public static IReadOnlyList<string> AudioExtensions { get; } =
    [
        ".mp3", ".wav", ".flac", ".m4a", ".m4b", ".m4r", ".aac", ".adts", ".ogg", ".oga", ".opus", ".spx",
        ".wma", ".aiff", ".aif", ".aifc", ".alac", ".caf", ".ape", ".wv", ".tta", ".tak", ".mpc", ".ofr",
        ".ac3", ".eac3", ".ec3", ".dts", ".dtshd", ".thd", ".mlp", ".mka", ".amr", ".awb", ".3ga",
        ".au", ".snd", ".w64", ".rf64", ".bwf", ".ra", ".rm", ".mp2", ".mp1", ".mpa", ".gsm", ".voc",
        ".dsf", ".dff", ".sbc", ".aptx", ".aptxhd", ".lc3", ".c2", ".g722", ".tco", ".lbc", ".adx",
        ".dfpwm", ".shn", ".vqf", ".8svx", ".iff", ".sln", ".pcm", ".weba", ".xwma", ".xma", ".hca",
    ];

    public static IReadOnlyList<string> VideoExtensions { get; } =
    [
        ".mp4", ".m4v", ".mkv", ".webm", ".mov", ".avi", ".wmv", ".asf", ".flv", ".ts", ".mts", ".m2ts",
        ".mpg", ".mpeg", ".vob", ".3gp", ".3g2", ".ogv", ".mxf", ".rmvb", ".divx",
    ];

    private static readonly HashSet<string> All =
        new(AudioExtensions.Concat(VideoExtensions), StringComparer.OrdinalIgnoreCase);

    public static bool IsSupported(string path) => All.Contains(Path.GetExtension(path));

    /// <summary>Expands folders (recursively) into the supported files they contain.</summary>
    public static IEnumerable<(string File, string? Root)> Expand(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                var root = Path.GetFullPath(p);
                IEnumerable<string> files;
                try
                {
                    files = Directory.EnumerateFiles(root, "*", new EnumerationOptions
                    {
                        RecurseSubdirectories = true,
                        IgnoreInaccessible = true,
                        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
                    }).Where(IsSupported).Order(StringComparer.OrdinalIgnoreCase).ToList();
                }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                foreach (var f in files) yield return (f, root);
            }
            else if (File.Exists(p))
            {
                // A file dropped directly is accepted even with an unknown
                // extension: ffprobe decides whether it has audio.
                yield return (Path.GetFullPath(p), null);
            }
        }
    }
}
