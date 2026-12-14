namespace WinConvert.Core;

public enum ExistingFilePolicy
{
    Rename,
    Overwrite,
    Skip,
}

public sealed record OutputSettings(string? OutputFolder, bool PreserveFolderStructure, ExistingFilePolicy Policy, string? NamePattern = null);

public static class OutputPlanner
{
    public static string TargetPath(string source, string? sourceRoot, AudioFormat format, OutputSettings settings, MediaInfo? info = null) =>
        TargetPath(source, sourceRoot, format.Extension, settings, info);

    public static string? Plan(string source, string? sourceRoot, AudioFormat format, OutputSettings settings, ISet<string> reserved, MediaInfo? info = null) =>
        Plan(source, sourceRoot, format.Extension, settings, reserved, info);

    public static string TargetPath(string source, string? sourceRoot, string extension, OutputSettings settings, MediaInfo? info = null)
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

        var name = NamePattern.Apply(settings.NamePattern, sourceFull, info?.Tags) ?? Path.GetFileNameWithoutExtension(sourceFull);
        return Path.GetFullPath(Path.Combine(dir, name + "." + extension));
    }

    public static string? Plan(string source, string? sourceRoot, string extension, OutputSettings settings, ISet<string> reserved, MediaInfo? info = null)
    {
        var sourceFull = Path.GetFullPath(source);
        var candidate = TargetPath(source, sourceRoot, extension, settings, info);
        var dir = Path.GetDirectoryName(candidate)!;
        var name = Path.GetFileNameWithoutExtension(candidate);
        var ext = "." + extension;

        bool IsSource(string c) => string.Equals(c, sourceFull, StringComparison.OrdinalIgnoreCase);
        bool Taken(string c) => reserved.Contains(c) || IsSource(c) || File.Exists(c);

        if (!Taken(candidate))
        {
            reserved.Add(candidate);
            return candidate;
        }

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
