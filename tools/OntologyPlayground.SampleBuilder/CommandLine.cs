namespace OntologyPlayground.SampleBuilder;

/// <summary>Parsed arguments: a command, the repository root, flags and <c>--name value</c> options.</summary>
internal sealed record CommandLine(string Name, string? RepositoryRoot, bool UpdateChecksum, IReadOnlyDictionary<string, string> Values, bool DryRun = false)
{
    private static readonly HashSet<string> ValueOptions = new(StringComparer.Ordinal)
    {
        "--sample", "--samples", "--data-policy", "--model", "--max-cost", "--provider", "--endpoint", "--repeats",
    };

    public static bool TryParse(IReadOnlyList<string> args, out CommandLine command)
    {
        command = new CommandLine(string.Empty, null, false, new Dictionary<string, string>());
        if (args.Count == 0 || args[0].StartsWith('-'))
        {
            return false;
        }

        string? repository = null;
        var updateChecksum = false;
        var dryRun = false;
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var options = new Queue<string>(args.Skip(1));
        while (options.TryDequeue(out var option))
        {
            if (option == "--update-checksum")
            {
                updateChecksum = true;
            }
            else if (option == "--dry-run")
            {
                dryRun = true;
            }
            else if (option == "--repo" && options.TryDequeue(out var root))
            {
                repository = root;
            }
            else if (ValueOptions.Contains(option) && options.TryDequeue(out var value))
            {
                values[option] = value;
            }
            else
            {
                return false;
            }
        }

        command = new CommandLine(args[0], repository, updateChecksum, values, dryRun);
        return true;
    }

    public string? Value(string option) => Values.TryGetValue(option, out var value) ? value : null;
}

internal static class ExitCodes
{
    public const int Success = 0;
    public const int Failure = 1;
    public const int Usage = 2;
}
