using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace OntologyPlayground.SampleBuilder;

/// <summary>
/// Records the SHA-256 of every <c>questions.json</c> (questions, gold SQL and predictions) in
/// <c>docs/query-evaluation.md</c> before the model runs, and checks the files against that record whenever the report is
/// written again. The record is written once; it is never overwritten.
/// </summary>
internal static partial class PredictionRecord
{
    public const string Start = "<!-- predictions:start -->";
    public const string End = "<!-- predictions:end -->";

    public static async Task<int> RunAsync(string repositoryRoot, CancellationToken cancellationToken)
    {
        var path = ReportPath(repositoryRoot);
        var report = File.Exists(path) ? await File.ReadAllTextAsync(path, cancellationToken) : string.Empty;
        if (Extract(report) is not null)
        {
            throw new InvalidOperationException($"The predictions are already recorded in {path}; the record is never overwritten.");
        }

        var hashes = await HashesAsync(repositoryRoot, cancellationToken);
        var block = new StringBuilder()
            .Append(Start).Append('\n')
            .Append("## Predictions recorded before the run\n\n")
            .Append(CultureInfo.InvariantCulture, $"Recorded {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm} UTC, before `scripts/precompute-queries.sh` ran with the round-2 questions. SHA-256 of each `questions.json` (questions, gold SQL, predictions and their reasons):\n\n")
            .Append("| Sample | SHA-256 of questions.json |\n|---|---|\n");
        foreach (var (sample, hash) in hashes)
        {
            block.Append(CultureInfo.InvariantCulture, $"| {sample} | `{hash}` |\n");
        }

        block.Append(End);
        var marker = report.IndexOf("## Findings", StringComparison.Ordinal);
        var updated = marker >= 0 ? report.Insert(marker, block + "\n\n") : report + "\n" + block + "\n";
        await File.WriteAllTextAsync(path, updated, cancellationToken);
        foreach (var (sample, hash) in hashes)
        {
            Console.WriteLine($"recorded  {sample} {hash}");
        }

        Console.WriteLine($"wrote     {path}");
        return ExitCodes.Success;
    }

    /// <summary>The recorded block, markers included, or null.</summary>
    public static string? Extract(string report)
    {
        var start = report.IndexOf(Start, StringComparison.Ordinal);
        var end = report.IndexOf(End, StringComparison.Ordinal);
        return start >= 0 && end > start ? report[start..(end + End.Length)] : null;
    }

    /// <summary>Compares the recorded hashes with the files as they are now.</summary>
    public static async Task<string> CheckAsync(string repositoryRoot, string block, CancellationToken cancellationToken)
    {
        var recorded = RowRegex().Matches(block).ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value, StringComparer.Ordinal);
        var current = await HashesAsync(repositoryRoot, cancellationToken);
        var lines = current.Select(pair => Status(pair.Sample, pair.Hash, recorded.GetValueOrDefault(pair.Sample)));
        return "Check when this report was written: " + string.Join("; ", lines) + ".";
    }

    private static string Status(string sample, string current, string? recorded)
    {
        if (recorded is null)
        {
            return $"**{sample}: no recorded hash**";
        }

        return recorded == current ? $"{sample} matches" : $"**{sample}: questions.json changed after the predictions were recorded**";
    }

    private static async Task<List<(string Sample, string Hash)>> HashesAsync(string repositoryRoot, CancellationToken cancellationToken)
    {
        var result = new List<(string, string)>();
        foreach (var folder in Directory.EnumerateDirectories(Path.Combine(repositoryRoot, "samples")).Order(StringComparer.Ordinal))
        {
            var file = Path.Combine(folder, "questions.json");
            if (File.Exists(file))
            {
                var bytes = await File.ReadAllBytesAsync(file, cancellationToken);
                result.Add((Path.GetFileName(folder), Convert.ToHexStringLower(SHA256.HashData(bytes))));
            }
        }

        return result;
    }

    private static string ReportPath(string repositoryRoot) => Path.Combine(repositoryRoot, "docs", "query-evaluation.md");

    [GeneratedRegex(@"^\| (\S+) \| `([0-9a-f]{64})` \|$", RegexOptions.Multiline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex RowRegex();
}
