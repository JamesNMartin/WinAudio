using WinConvert.Core;

namespace WinConvert.Cli;

internal sealed record OptionSpec(string Name, char? Short = null, bool TakesValue = false);

internal sealed class ParsedArgs
{
    private readonly Dictionary<string, string?> _values = new(StringComparer.Ordinal);

    public List<string> Positionals { get; } = [];

    public void Set(string name, string? value)
    {
        if (_values.ContainsKey(name)) throw new UsageException($"--{name} was given more than once.");
        _values[name] = value;
    }

    public bool Has(string name) => _values.ContainsKey(name);

    public string? Get(string name) => _values.TryGetValue(name, out var v) ? v : null;

    public void MaxPositionals(int max)
    {
        if (Positionals.Count > max)
            throw new UsageException($"Unexpected argument \"{Positionals[max]}\".");
    }
}

internal static class ArgParser
{
    public static ParsedArgs Parse(IReadOnlyList<string> args, IReadOnlyList<OptionSpec> specs)
    {
        var result = new ParsedArgs();
        var onlyPositionals = false;
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (onlyPositionals || arg == "-" || !arg.StartsWith('-'))
            {
                result.Positionals.Add(arg);
                continue;
            }
            if (arg == "--")
            {
                onlyPositionals = true;
                continue;
            }

            string? inlineValue = null;
            OptionSpec? spec;
            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                var body = arg[2..];
                var eq = body.IndexOf('=');
                if (eq >= 0)
                {
                    inlineValue = body[(eq + 1)..];
                    body = body[..eq];
                }
                spec = specs.FirstOrDefault(s => s.Name == body)
                    ?? throw new UsageException($"Unknown option \"--{body}\".");
            }
            else
            {
                if (arg.Length < 2) throw new UsageException($"Unknown option \"{arg}\".");
                spec = specs.FirstOrDefault(s => s.Short == arg[1])
                    ?? throw new UsageException($"Unknown option \"-{arg[1]}\".");
                if (arg.Length > 2) inlineValue = arg[2..].TrimStart('=');
            }

            if (!spec.TakesValue)
            {
                if (inlineValue is not null) throw new UsageException($"--{spec.Name} doesn't take a value.");
                result.Set(spec.Name, null);
                continue;
            }
            var value = inlineValue;
            if (value is null)
            {
                if (i + 1 >= args.Count) throw new UsageException($"--{spec.Name} needs a value.");
                value = args[++i];
            }
            result.Set(spec.Name, value);
        }
        return result;
    }
}

internal static class InputExpander
{
    public static List<(string File, string? Root)> Expand(IEnumerable<string> inputs)
    {
        var results = new List<(string File, string? Root)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var input in inputs)
        {
            IEnumerable<(string File, string? Root)> found;
            var name = Path.GetFileName(input);
            if (name.IndexOfAny(['*', '?']) >= 0)
            {
                var dir = Path.GetDirectoryName(input);
                dir = string.IsNullOrEmpty(dir) ? Directory.GetCurrentDirectory() : Path.GetFullPath(dir);
                if (dir.IndexOfAny(['*', '?']) >= 0)
                    throw new UsageException($"Wildcards only work in the file name part of \"{input}\".");
                found = Directory.Exists(dir)
                    ? Directory.EnumerateFiles(dir, name)
                        .Where(SupportedInputs.IsSupported)
                        .Order(StringComparer.OrdinalIgnoreCase)
                        .Select(f => (f, (string?)null))
                    : [];
            }
            else if (File.Exists(input) || Directory.Exists(input))
            {
                found = SupportedInputs.Expand([input]);
            }
            else
            {
                throw new UsageException($"\"{input}\" doesn't exist.");
            }
            foreach (var item in found)
                if (seen.Add(item.File)) results.Add(item);
        }
        return results;
    }
}
