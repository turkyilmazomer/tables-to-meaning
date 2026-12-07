using System.Collections.Frozen;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace TablesToMeaning.SampleBuilder;

/// <summary>
/// Builds the Northwind sample from the vendored jpwhite3/northwind-SQLite3 <c>create.sql</c>
/// (original data size; the upstream population script that inflates orders is not used).
/// </summary>
internal static class NorthwindBuilder
{
    /// <summary>Row counts implied by the INSERT statements in the pinned create.sql.</summary>
    private static readonly FrozenDictionary<string, long> ExpectedRowCounts = new Dictionary<string, long>(StringComparer.Ordinal)
    {
        ["Categories"] = 8,
        ["CustomerCustomerDemo"] = 0,
        ["CustomerDemographics"] = 0,
        ["Customers"] = 93,
        ["Employees"] = 9,
        ["EmployeeTerritories"] = 49,
        ["Order Details"] = 2155,
        ["Orders"] = 830,
        ["Products"] = 77,
        ["Regions"] = 4,
        ["Shippers"] = 3,
        ["Suppliers"] = 29,
        ["Territories"] = 53,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static async Task<int> RunAsync(string repositoryRoot, bool updateChecksum, CancellationToken cancellationToken)
    {
        var sampleDirectory = Path.Combine(repositoryRoot, "samples", "northwind");
        var scriptPath = Path.Combine(sampleDirectory, "source", "create.sql");
        var databasePath = Path.Combine(sampleDirectory, "db.sqlite");

        // The input script is pinned too, so the build only ever executes reviewed SQL.
        await Checksums.VerifyOrUpdateAsync(scriptPath, update: false, cancellationToken);

        var temporaryPath = databasePath + ".building";
        File.Delete(temporaryPath);
        await BuildAsync(scriptPath, temporaryPath, cancellationToken);
        await AssertExpectedContentAsync(temporaryPath, cancellationToken);
        File.Move(temporaryPath, databasePath, overwrite: true);

        await Checksums.VerifyOrUpdateAsync(databasePath, updateChecksum, cancellationToken);
        return ExitCodes.Success;
    }

    private static async Task BuildAsync(string scriptPath, string databasePath, CancellationToken cancellationToken)
    {
        var script = await File.ReadAllTextAsync(scriptPath, cancellationToken);
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            // The upstream script loads rows in an order that needs FK enforcement off; its own
            // PRAGMA foreign_keys=off has no effect inside our transaction, so disable it per connection.
            ForeignKeys = false,
        }.ToString();

        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            foreach (var statement in SqlScript.SplitStatements(script).Where(IsSchemaOrData))
            {
                await using var command = connection.CreateCommand();
                command.Transaction = (SqliteTransaction)transaction;
                command.CommandText = statement;
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        // Compact the file so the output is small and byte-for-byte reproducible.
        await using var vacuum = connection.CreateCommand();
        vacuum.CommandText = "VACUUM;";
        await vacuum.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Top-level SELECTs in the upstream script are ad-hoc checks; they do not change the database.</summary>
    private static bool IsSchemaOrData(string statement) =>
        !statement.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase);

    private static async Task AssertExpectedContentAsync(string databasePath, CancellationToken cancellationToken)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString();
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        foreach (var (table, expected) in ExpectedRowCounts)
        {
            await using var command = CreateCountCommand(connection, table);
            var actual = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
            if (actual != expected)
            {
                throw new InvalidOperationException($"Northwind table '{table}' has {actual} rows, expected {expected}.");
            }
        }

        await using var tables = connection.CreateCommand();
        tables.CommandText = "SELECT COUNT(*) FROM sqlite_schema WHERE type = 'table' AND name NOT LIKE 'sqlite_%';";
        var tableCount = Convert.ToInt64(await tables.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
        if (tableCount != ExpectedRowCounts.Count)
        {
            throw new InvalidOperationException($"Northwind has {tableCount} tables, expected {ExpectedRowCounts.Count}.");
        }

        await using var foreignKeyCheck = connection.CreateCommand();
        foreignKeyCheck.CommandText = "SELECT COUNT(*) FROM pragma_foreign_key_check;";
        var violations = Convert.ToInt64(await foreignKeyCheck.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);

        Console.WriteLine($"content   {tableCount} tables with expected row counts; foreign key violations in data: {violations}");
    }

    private static SqliteCommand CreateCountCommand(SqliteConnection connection, string table)
    {
        var command = connection.CreateCommand();
        var quoted = "\"" + table.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
#pragma warning disable S2077 // Identifiers cannot be parameters; the name comes from a fixed allow-list and is quoted.
        command.CommandText = "SELECT COUNT(*) FROM " + quoted + ";";
#pragma warning restore S2077
        return command;
    }
}
