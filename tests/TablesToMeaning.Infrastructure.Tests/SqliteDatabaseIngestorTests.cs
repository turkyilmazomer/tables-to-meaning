using Microsoft.Extensions.Options;
using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Infrastructure.Sqlite;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class SqliteDatabaseIngestorTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("op-ingest-");

    [Theory]
    [MemberData(nameof(SampleDatabases.All), MemberType = typeof(SampleDatabases))]
    public async Task Accepts_the_bundled_samples(string sampleId)
    {
        var ingested = await CreateIngestor().IngestAsync(RepositoryPaths.SampleDatabase(sampleId), TestContext.Current.CancellationToken);

        ingested.TableCount.ShouldBeGreaterThan(0);
        ingested.FileBytes.ShouldBe(new FileInfo(RepositoryPaths.SampleDatabase(sampleId)).Length);
    }

    [Fact]
    public async Task Rejects_a_missing_file()
    {
        var exception = await Should.ThrowAsync<DatabaseRejectedException>(
            () => CreateIngestor().IngestAsync(Path.Combine(_temp.FullName, "missing.sqlite"), TestContext.Current.CancellationToken));

        exception.Message.ShouldContain("not found");
    }

    [Fact]
    public async Task Rejects_a_file_that_is_not_sqlite()
    {
        var path = Path.Combine(_temp.FullName, "notes.sqlite");
        await File.WriteAllTextAsync(path, "this is plain text, not a database", TestContext.Current.CancellationToken);

        var exception = await Should.ThrowAsync<DatabaseRejectedException>(
            () => CreateIngestor().IngestAsync(path, TestContext.Current.CancellationToken));

        exception.Message.ShouldContain("not a SQLite database");
    }

    [Fact]
    public async Task Rejects_a_file_over_the_size_limit()
    {
        var ingestor = CreateIngestor(new IngestOptions { MaxFileBytes = 1024 });

        var exception = await Should.ThrowAsync<DatabaseRejectedException>(
            () => ingestor.IngestAsync(RepositoryPaths.SampleDatabase(SampleDatabases.Chinook), TestContext.Current.CancellationToken));

        exception.Message.ShouldContain("larger than");
    }

    [Fact]
    public async Task Counts_rows_and_cells_for_the_triple_estimate()
    {
        var ingested = await CreateIngestor().IngestAsync(RepositoryPaths.SampleDatabase(SampleDatabases.Aero), TestContext.Current.CancellationToken);

        ingested.TotalRows.ShouldBe(9487);
        ingested.Cells.ShouldBeGreaterThan(ingested.TotalRows);
        ingested.EstimatedTriples.ShouldBe(ingested.TotalRows + ingested.Cells);
    }

    [Fact]
    public async Task Rejects_a_database_over_the_row_limit()
    {
        var ingestor = CreateIngestor(new IngestOptions { MaxTotalRows = 100 });

        var exception = await Should.ThrowAsync<DatabaseRejectedException>(
            () => ingestor.IngestAsync(RepositoryPaths.SampleDatabase(SampleDatabases.Chinook), TestContext.Current.CancellationToken));

        exception.Message.ShouldContain("rows; the limit is 100");
    }

    [Fact]
    public async Task Rejects_virtual_tables()
    {
        await using var database = await TestDatabase.CreateAsync("virtual-table.sql", TestContext.Current.CancellationToken);

        var exception = await Should.ThrowAsync<DatabaseRejectedException>(
            () => CreateIngestor().IngestAsync(database.Path, TestContext.Current.CancellationToken));

        exception.Message.ShouldContain("virtual tables");
    }

    [Fact]
    public async Task Rejects_a_database_over_the_table_limit()
    {
        var ingestor = CreateIngestor(new IngestOptions { MaxTables = 5 });

        var exception = await Should.ThrowAsync<DatabaseRejectedException>(
            () => ingestor.IngestAsync(RepositoryPaths.SampleDatabase(SampleDatabases.Chinook), TestContext.Current.CancellationToken));

        exception.Message.ShouldContain("the limit is 5");
    }

    [Fact]
    public async Task Rejects_a_corrupted_database()
    {
        var path = Path.Combine(_temp.FullName, "corrupted.sqlite");
        File.Copy(RepositoryPaths.SampleDatabase(SampleDatabases.Chinook), path);
        await using (var stream = File.OpenWrite(path))
        {
            // Overwrite page 2 onwards (keep the 100-byte header valid) so the B-tree structure is broken.
            stream.Position = 4096;
            await stream.WriteAsync(new byte[16 * 1024], TestContext.Current.CancellationToken);
        }

        await Should.ThrowAsync<DatabaseRejectedException>(
            () => CreateIngestor().IngestAsync(path, TestContext.Current.CancellationToken));
    }

    public void Dispose() => _temp.Delete(recursive: true);

    private static SqliteDatabaseIngestor CreateIngestor(IngestOptions? options = null) =>
        new(Options.Create(options ?? new IngestOptions()));
}
