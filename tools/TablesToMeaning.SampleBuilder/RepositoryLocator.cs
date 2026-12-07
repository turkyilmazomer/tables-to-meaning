namespace TablesToMeaning.SampleBuilder;

internal static class RepositoryLocator
{
    private const string SolutionFileName = "TablesToMeaning.slnx";

    public static string Resolve(string? explicitRoot)
    {
        if (explicitRoot is not null)
        {
            var full = Path.GetFullPath(explicitRoot);
            return File.Exists(Path.Combine(full, SolutionFileName))
                ? full
                : throw new InvalidOperationException($"{SolutionFileName} not found in {full}.");
        }

        var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, SolutionFileName)))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException($"Run inside the repository or pass --repo (no {SolutionFileName} found).");
    }
}
