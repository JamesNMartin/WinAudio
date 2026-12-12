namespace WinAudio.Core;

public enum ExistingFilePolicy
{
    /// <summary>Add " (2)", " (3)", ... to the new file's name.</summary>
    Rename,
    Overwrite,
    Skip,
}

/// <param name="OutputFolder">Null writes next to each source file.</param>
/// <param name="PreserveFolderStructure">When a folder was added, recreate its subfolders under <paramref name="OutputFolder"/>.</param>
public sealed record OutputSettings(string? OutputFolder, bool PreserveFolderStructure, ExistingFilePolicy Policy);

/// <summary>Decides where each converted file goes.</summary>
public static class OutputPlanner
{
    /// <summary>
    /// Returns the output path, or null if the file should be skipped. Paths handed out
    /// are added to <paramref name="reserved"/> so two sources never write the same file
    /// (e.g. song.mp3 and song.wav both becoming song.flac).
    /// </summary>
    /// <param name="sourceRoot">The folder the user added that contains <paramref name="source"/>, if any.</param>
    public static string? Plan(string source, string? sourceRoot, AudioFormat format, OutputSettings settings, ISet<string> reserved)
    {
        var sourceFull = Path.GetFullPath(source);
        var sourceDir = Path.GetDirectoryName(sourceFull)!;
        var dir = sourceDir;

        if (!string.IsNullOrWhiteSpace(settings.OutputFolder))
        {
            dir = settings.OutputFolder;
            if (settings.PreserveFolderStructure && sourceRoot is not null)
            {
                var rootName = Path.GetFileName(Path.TrimEndingDirectorySeparator(sourceRoot));
                var relative = Path.GetRelativePath(sourceRoot, sourceDir);
                dir = Path.Combine(dir, rootName, relative);
            }
        }

        var name = Path.GetFileNameWithoutExtension(sourceFull);
        var ext = "." + format.Extension;
        var candidate = Path.GetFullPath(Path.Combine(dir, name + ext));

        bool IsSource(string c) => string.Equals(c, sourceFull, StringComparison.OrdinalIgnoreCase);
        bool Taken(string c) => reserved.Contains(c) || IsSource(c) || File.Exists(c);

        if (!Taken(candidate))
        {
            reserved.Add(candidate);
            return candidate;
        }

        // An existing file from before this batch (never the source itself).
        if (!reserved.Contains(candidate) && !IsSource(candidate))
        {
            if (settings.Policy == ExistingFilePolicy.Skip) return null;
            if (settings.Policy == ExistingFilePolicy.Overwrite)
            {
                reserved.Add(candidate);
                return candidate;
            }
        }

        for (var i = 2; ; i++)
        {
            var alt = Path.GetFullPath(Path.Combine(dir, $"{name} ({i}){ext}"));
            if (!Taken(alt))
            {
                reserved.Add(alt);
                return alt;
            }
        }
    }
}
