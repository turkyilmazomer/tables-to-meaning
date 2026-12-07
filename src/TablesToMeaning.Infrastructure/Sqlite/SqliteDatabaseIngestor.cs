using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Application.Ports;

namespace TablesToMeaning.Infrastructure.Sqlite;

/// <summary>
/// Validates a SQLite file: size limit, file header, read-only immutable open, <c>PRAGMA integrity_check</c>, no
/// virtual tables (full-text or spatial modules), the table limit and the row limit. Rejection messages are safe to show
/// to users.
/// </summary>
internal sealed class SqliteDatabaseIngestor(IOptions<IngestOptions> options) : IDatabaseIngestor
{
    private const string IntegrityOk = "ok";
    private static readonly byte[] SqliteHeader = Encoding.ASCII.GetBytes("SQLite format 3\0");

    public async Task<IngestedDatabase> IngestAsync(string databasePath, CancellationToken cancellationToken)
    {
        var limits = options.Value;
        var file = new FileInfo(databasePath);
        if (!file.Exists)
        {
            throw new DatabaseRejectedException("The database file was not found.");
        }

        if (file.Length > limits.MaxFileBytes)
        {
            throw new DatabaseRejectedException($"The database is larger than the {limits.MaxFileBytes / IngestOptions.BytesPerMegabyte} MB limit.");
        }

        if (!await HasSqliteHeaderAsync(file, cancellationToken))
        {
            throw new DatabaseRejectedException("The file is not a SQLite database.");
        }

        try
        {
            await using var connection = await SqliteDatabase.OpenReadOnlyAsync(file.FullName, cancellationToken);
            await EnsureIntegrityAsync(connection, cancellationToken);
            await EnsureNoVirtualTablesAsync(connection, cancellationToken);
            var tables = await TablesAsync(connection, cancellationToken);
            if (tables.Count > limits.MaxTables)
            {
                throw new DatabaseRejectedException($"The database has {tables.Count} tables; the limit is {limits.MaxTables}.");
            }

            var (rows, cells) = await CountRowsAsync(connection, tables, cancellationToken);
            if (rows > limits.MaxTotalRows)
            {
                throw new DatabaseRejectedException($"The database has {rows:N0} rows; the limit is {limits.MaxTotalRows:N0}.");
            }

            return new IngestedDatabase(file.FullName, file.Length, tables.Count, rows, cells);
        }
        catch (SqliteException exception)
        {
            throw new DatabaseRejectedException("The database could not be read.", exception);
        }
    }

    private static async Task<bool> HasSqliteHeaderAsync(FileInfo file, CancellationToken cancellationToken)
    {
        var buffer = new byte[SqliteHeader.Length];
        await using var stream = file.OpenRead();
        var read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        return read == buffer.Length && buffer.AsSpan().SequenceEqual(SqliteHeader);
    }

    private static async Task EnsureIntegrityAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = SqliteDatabase.CreateCommand(connection, "PRAGMA integrity_check;");
        var result = await command.ExecuteScalarAsync(cancellationToken) as string;
        if (!string.Equals(result, IntegrityOk, StringComparison.Ordinal))
        {
            throw new DatabaseRejectedException("The database failed the integrity check.");
        }
    }

    private static async Task EnsureNoVirtualTablesAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = SqliteDatabase.CreateCommand(
            connection,
            "SELECT COUNT(*) FROM sqlite_schema WHERE type = 'table' AND sql LIKE 'CREATE VIRTUAL TABLE%';");
        if (await SqliteDatabase.ScalarInt64Async(command, cancellationToken) > 0)
        {
            throw new DatabaseRejectedException("The database uses virtual tables (for example full-text search), which are not supported.");
        }
    }

    private static async Task<List<string>> TablesAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = SqliteDatabase.CreateCommand(
            connection,
            "SELECT name FROM sqlite_schema WHERE type = 'table' AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\' ORDER BY name;");
        var tables = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            tables.Add(reader.GetString(0));
        }

        return tables;
    }

    /// <summary>Rows in all tables, and rows times columns (an upper bound of the cells that become triples).</summary>
    private static async Task<(long Rows, long Cells)> CountRowsAsync(SqliteConnection connection, List<string> tables, CancellationToken cancellationToken)
    {
        long rows = 0;
        long cells = 0;
        foreach (var table in tables)
        {
            await using var count = SqliteDatabase.CreateCommand(connection, $"SELECT COUNT(*) FROM {SqliteDatabase.Quote(table)};");
            var tableRows = await SqliteDatabase.ScalarInt64Async(count, cancellationToken);
            await using var columns = SqliteDatabase.CreateCommand(connection, "SELECT COUNT(*) FROM pragma_table_info($table);", ("$table", table));
            rows += tableRows;
            cells += tableRows * await SqliteDatabase.ScalarInt64Async(columns, cancellationToken);
        }

        return (rows, cells);
    }
}
