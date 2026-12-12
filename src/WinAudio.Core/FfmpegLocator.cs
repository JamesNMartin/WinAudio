namespace WinAudio.Core;

/// <summary>Finds ffmpeg.exe and ffprobe.exe on this machine.</summary>
public static class FfmpegLocator
{
    public sealed record FfmpegPaths(string Ffmpeg, string Ffprobe);

    /// <summary>The FFmpeg built into WinAudio: the ffmpeg folder next to the app. This is the only one the app uses.</summary>
    public static FfmpegPaths? FindBuiltIn()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "ffmpeg");
        var ffmpeg = Path.Combine(dir, "ffmpeg.exe");
        var ffprobe = Path.Combine(dir, "ffprobe.exe");
        return File.Exists(ffmpeg) && File.Exists(ffprobe) ? new FfmpegPaths(ffmpeg, ffprobe) : null;
    }

    /// <summary>
    /// Searches this PC for an FFmpeg (used by the tests and tooling, not by the app).
    /// Returns the first location that has both ffmpeg.exe and ffprobe.exe.
    /// </summary>
    /// <param name="preferred">A user-chosen ffmpeg.exe path or folder, checked first.</param>
    public static FfmpegPaths? Find(string? preferred = null)
    {
        foreach (var dir in CandidateDirectories(preferred))
        {
            try
            {
                var ffmpeg = Path.Combine(dir, "ffmpeg.exe");
                var ffprobe = Path.Combine(dir, "ffprobe.exe");
                if (File.Exists(ffmpeg) && File.Exists(ffprobe))
                    return new FfmpegPaths(ffmpeg, ffprobe);
            }
            catch (ArgumentException) { }
        }
        return null;
    }

    private static IEnumerable<string> CandidateDirectories(string? preferred)
    {
        if (!string.IsNullOrWhiteSpace(preferred))
            yield return File.Exists(preferred) ? Path.GetDirectoryName(preferred)! : preferred;

        var appDir = AppContext.BaseDirectory;
        yield return Path.Combine(appDir, "ffmpeg");
        yield return Path.Combine(appDir, "ffmpeg", "bin");
        yield return appDir;

        // PATH, both process and the user/machine values (a GUI app started
        // before a winget install won't see the updated process PATH).
        var pathVars = new[]
        {
            Environment.GetEnvironmentVariable("PATH"),
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User),
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine),
        };
        foreach (var pv in pathVars)
            foreach (var d in (pv ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                yield return Environment.ExpandEnvironmentVariables(d.Trim('"'));

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var wingetPackages = Path.Combine(local, "Microsoft", "WinGet", "Packages");
        if (Directory.Exists(wingetPackages))
        {
            foreach (var pkg in SafeDirs(wingetPackages, "*FFmpeg*"))
            {
                foreach (var build in SafeDirs(pkg, "*"))
                    yield return Path.Combine(build, "bin");
                yield return Path.Combine(pkg, "bin");
            }
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Path.Combine(home, "scoop", "apps", "ffmpeg", "current", "bin");
        yield return @"C:\ProgramData\chocolatey\lib\ffmpeg\tools\ffmpeg\bin";
        yield return @"C:\ffmpeg\bin";
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ffmpeg", "bin");
    }

    private static IEnumerable<string> SafeDirs(string dir, string pattern)
    {
        try { return Directory.GetDirectories(dir, pattern); }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }
}
