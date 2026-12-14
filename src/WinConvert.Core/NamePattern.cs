using System.Globalization;
using System.Text;

namespace WinConvert.Core;

public static class NamePattern
{
    public static IReadOnlyList<(string Token, string Description)> Tokens { get; } =
    [
        ("{name}", "Original file name"),
        ("{title}", "Title"),
        ("{artist}", "Artist"),
        ("{album}", "Album"),
        ("{albumartist}", "Album artist"),
        ("{track}", "Track number; {track:00} pads it to two digits"),
        ("{disc}", "Disc number"),
        ("{year}", "Year"),
        ("{genre}", "Genre"),
    ];

    private static readonly Dictionary<string, string[]> TagKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["title"] = ["title"],
        ["artist"] = ["artist", "album_artist", "albumartist"],
        ["album"] = ["album"],
        ["albumartist"] = ["album_artist", "albumartist", "album artist", "artist"],
        ["track"] = ["track", "tracknumber"],
        ["disc"] = ["disc", "discnumber"],
        ["year"] = ["date", "year", "originaldate", "originalyear"],
        ["genre"] = ["genre"],
    };

    private static readonly HashSet<char> Invalid = [.. Path.GetInvalidFileNameChars(), '/', '\\', ':', '*', '?', '"', '<', '>', '|'];

    public static string? Validate(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return null;
        try
        {
            foreach (var (name, _) in Parse(pattern).Where(p => p.IsToken))
            {
                var (key, format) = SplitToken(name);
                if (key != "name" && !TagKeys.ContainsKey(key))
                    return $"Unknown field {{{name}}}. Use {string.Join(", ", Tokens.Select(t => t.Token))}.";
                if (format is not null && key is not ("track" or "disc"))
                    return $"Only {{track}} and {{disc}} can be padded, as in {{track:00}}.";
                if (format is not null && format.Any(c => c != '0'))
                    return $"Pad numbers with zeros, as in {{{key}:00}}.";
            }
        }
        catch (FormatException ex)
        {
            return ex.Message;
        }
        if (pattern.Replace('\\', '/').Split('/').Any(s => s.Trim() is ".." or "."))
            return "The pattern can't contain \".\" or \"..\" folders.";
        return null;
    }

    public static string? Apply(string? pattern, string sourcePath, IReadOnlyDictionary<string, string>? tags)
    {
        var original = Path.GetFileNameWithoutExtension(sourcePath);
        if (string.IsNullOrWhiteSpace(pattern) || Validate(pattern) is not null) return null;

        var sb = new StringBuilder();
        foreach (var (text, isToken) in Parse(pattern))
        {
            if (!isToken)
            {
                sb.Append(text);
                continue;
            }
            var (key, format) = SplitToken(text);
            if (key == "name")
            {
                sb.Append(original);
                continue;
            }
            var value = Lookup(key, tags);
            if (string.IsNullOrWhiteSpace(value)) return null;
            if (key is "track" or "disc")
            {
                value = value.Split('/')[0].Trim();
                if (format is not null && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
                    value = n.ToString(format, CultureInfo.InvariantCulture);
            }
            else if (key == "year" && value.Length >= 4 && value[..4].All(char.IsAsciiDigit))
            {
                value = value[..4];
            }
            sb.Append(value.Replace('/', '-').Replace('\\', '-'));
        }

        var segments = sb.ToString().Replace('\\', '/').Split('/')
            .Select(Clean)
            .Where(s => s.Length > 0)
            .ToList();
        return segments.Count == 0 ? null : Path.Combine([.. segments]);
    }

    public static string Clean(string segment)
    {
        var chars = segment.Select(c => Invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray();
        var s = new string(chars).Trim().TrimEnd('.').Trim();
        if (s is "." or "..") s = "_";
        return s.Length > 180 ? s[..180].TrimEnd() : s;
    }

    private static string? Lookup(string key, IReadOnlyDictionary<string, string>? tags)
    {
        if (tags is null) return null;
        foreach (var k in TagKeys[key])
            if (tags.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v)) return v.Trim();
        return null;
    }

    private static (string Key, string? Format) SplitToken(string token)
    {
        var i = token.IndexOf(':');
        return i < 0 ? (token.Trim().ToLowerInvariant(), null) : (token[..i].Trim().ToLowerInvariant(), token[(i + 1)..].Trim());
    }

    private static List<(string Text, bool IsToken)> Parse(string pattern)
    {
        var parts = new List<(string, bool)>();
        var sb = new StringBuilder();
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            if (c == '{' && i + 1 < pattern.Length && pattern[i + 1] == '{') { sb.Append('{'); i++; continue; }
            if (c == '}' && i + 1 < pattern.Length && pattern[i + 1] == '}') { sb.Append('}'); i++; continue; }
            if (c == '}') throw new FormatException("A \"}\" has no matching \"{\". Write \"}}\" for a literal brace.");
            if (c != '{') { sb.Append(c); continue; }
            var end = pattern.IndexOf('}', i + 1);
            if (end < 0) throw new FormatException("A \"{\" has no matching \"}\". Write \"{{\" for a literal brace.");
            if (sb.Length > 0) { parts.Add((sb.ToString(), false)); sb.Clear(); }
            parts.Add((pattern[(i + 1)..end], true));
            i = end;
        }
        if (sb.Length > 0) parts.Add((sb.ToString(), false));
        return parts;
    }
}
