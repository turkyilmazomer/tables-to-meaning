namespace TablesToMeaning.SampleBuilder;

/// <summary>Verifies every committed sample database (and pinned source script) against its checksum file.</summary>
internal static class SampleVerifier
{
    public static async Task<int> RunAsync(string repositoryRoot, CancellationToken cancellationToken)
    {
        var samplesRoot = Path.Combine(repositoryRoot, "samples");
        var targets = Directory.EnumerateFiles(samplesRoot, "*.sha256", SearchOption.AllDirectories)
            .Select(checksumFile => checksumFile[..^".sha256".Length])
            .Order(StringComparer.Ordinal)
            .ToList();

        if (targets.Count == 0)
        {
            throw new InvalidOperationException($"No checksum files found under {samplesRoot}.");
        }

        foreach (var target in targets)
        {
            if (!File.Exists(target))
            {
                throw new InvalidOperationException($"Checksummed file is missing: {target}.");
            }

            await Checksums.VerifyOrUpdateAsync(target, update: false, cancellationToken);
        }

        return ExitCodes.Success;
    }
}
