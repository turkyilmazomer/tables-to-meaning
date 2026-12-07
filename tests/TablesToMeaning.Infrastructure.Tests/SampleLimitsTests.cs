using Microsoft.Data.Sqlite;
using TablesToMeaning.Infrastructure.Sqlite;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests;

/// <summary>Guards that the bundled samples stay within the PLAN.md limits (20 MB, 100 tables, 200,000 materialized triples).</summary>
public sealed class SampleLimitsTests
{
    private const long MaterializationLimit = 200_000;

    [Theory]
    [MemberData(nameof(SampleDatabases.All), MemberType = typeof(SampleDatabases))]
    public async Task Sample_fits_the_ingest_and_materialization_limits(string sampleId)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var limits = new IngestOptions();
        var database = SampleDatabases.Ingested(sampleId);
        var schema = await new SqliteSchemaReader().ReadAsync(database, cancellationToken);

        database.FileBytes.ShouldBeLessThanOrEqualTo(limits.MaxFileBytes);
        schema.Tables.Count.ShouldBeLessThanOrEqualTo(limits.MaxTables);
        (await EstimateDirectMappingTriplesAsync(sampleId, cancellationToken)).ShouldBeLessThan(MaterializationLimit);
    }

    /// <summary>W3C Direct Mapping upper bound: one rdf:type per row, one literal per non-null cell, one link per non-null FK value.</summary>
    private static async Task<long> EstimateDirectMappingTriplesAsync(string sampleId, CancellationToken cancellationToken)
    {
        var database = SampleDatabases.Ingested(sampleId);
        var schema = await new SqliteSchemaReader().ReadAsync(database, cancellationToken);
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = RepositoryPaths.SampleDatabase(sampleId),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString();
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        long total = 0;
        foreach (var table in schema.Tables)
        {
            var foreignKeyColumns = schema.ForeignKeys.Where(foreignKey => foreignKey.FromTable == table.Name).SelectMany(foreignKey => foreignKey.FromColumns);
            var counted = table.Columns.Select(column => column.Name).Concat(foreignKeyColumns)
                .Select(column => $"COUNT({Quote(column)})");
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT(*) + {string.Join(" + ", counted)} FROM {Quote(table.Name)};";
            total += Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        }

        return total;
    }

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
