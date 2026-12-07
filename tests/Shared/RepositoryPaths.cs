namespace TablesToMeaning.Tests.Shared;

/// <summary>Locates the repository root (the folder containing TablesToMeaning.slnx) from the test output folder.</summary>
internal static class RepositoryPaths
{
    private const string SolutionFileName = "TablesToMeaning.slnx";

    public static string Root { get; } = FindRoot();

    public static string Samples => Path.Combine(Root, "samples");

    public static string SampleDatabase(string sampleId) => Path.Combine(Samples, sampleId, "db.sqlite");

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, SolutionFileName)))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException($"Could not locate {SolutionFileName} above {AppContext.BaseDirectory}.");
    }
}
