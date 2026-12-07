using Microsoft.Data.Sqlite;
using TablesToMeaning.Application.Ingest;

namespace TablesToMeaning.Infrastructure.Tests.Fixtures;

/// <summary>A temporary SQLite file built from a script in TestData/ (deleted on dispose).</summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private TestDatabase(string path) => Path = path;

    public string Path { get; }

    public IngestedDatabase AsIngested() => new(Path, new FileInfo(Path).Length, 0);

    public static async Task<TestDatabase> CreateAsync(string scriptName, CancellationToken cancellationToken)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"op-test-{Guid.NewGuid():N}.sqlite");
        var script = await File.ReadAllTextAsync(System.IO.Path.Combine(AppContext.BaseDirectory, "TestData", scriptName), cancellationToken);
        var connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();

        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        // Execute one statement at a time so an error can never be skipped silently.
        foreach (var statement in SplitStatements(script))
        {
            await using var command = connection.CreateCommand();
            command.CommandText = statement;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        return new TestDatabase(path);
    }

    public ValueTask DisposeAsync()
    {
        File.Delete(Path);
        return ValueTask.CompletedTask;
    }

    private static IEnumerable<string> SplitStatements(string script)
    {
        var lines = script.Split('\n').Where(line => !line.TrimStart().StartsWith("--", StringComparison.Ordinal));
        return string.Join('\n', lines)
            .Split(";\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(statement => statement.TrimEnd(';'))
            .Where(statement => statement.Length > 0);
    }
}
