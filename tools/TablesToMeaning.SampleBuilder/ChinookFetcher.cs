namespace TablesToMeaning.SampleBuilder;

/// <summary>Downloads the pinned Chinook SQLite release asset (lerocha/chinook-database, MIT).</summary>
internal static class ChinookFetcher
{
    private static readonly Uri AssetUri =
        new("https://github.com/lerocha/chinook-database/releases/download/v1.4.5/Chinook_Sqlite.sqlite");

    public static async Task<int> RunAsync(string repositoryRoot, bool updateChecksum, CancellationToken cancellationToken)
    {
        var databasePath = Path.Combine(repositoryRoot, "samples", "chinook", "db.sqlite");
        var temporaryPath = databasePath + ".downloading";

        using (var client = new HttpClient())
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd("tables-to-meaning-sample-builder");
            await using var source = await client.GetStreamAsync(AssetUri, cancellationToken);
            await using var target = File.Create(temporaryPath);
            await source.CopyToAsync(target, cancellationToken);
        }

        File.Move(temporaryPath, databasePath, overwrite: true);
        await Checksums.VerifyOrUpdateAsync(databasePath, updateChecksum, cancellationToken);
        return ExitCodes.Success;
    }
}
