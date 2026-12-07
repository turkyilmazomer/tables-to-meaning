using Microsoft.Data.Sqlite;
using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Infrastructure.Sqlite;

/// <summary>
/// Profiles columns with plain aggregate queries: null ratio, distinct count, min/max, top values and value pattern.
/// Binary values are excluded from min/max/top values; long text values are truncated.
/// </summary>
internal sealed class SqliteProfiler : IProfiler
{
    private const int TopValueCount = 5;
    private const int PatternSampleSize = 500;
    private const int MaxValueLength = 80;
    private const int RatioDecimals = 4;
    private const string Ellipsis = "…";

    // Result column ordinals of the statistics query.
    private const int NullsOrdinal = 0;
    private const int DistinctOrdinal = 1;
    private const int MinOrdinal = 2;
    private const int MaxOrdinal = 3;

    public async Task<IReadOnlyList<TableProfile>> ProfileAsync(IngestedDatabase database, SchemaModel schema, CancellationToken cancellationToken)
    {
        await using var connection = await SqliteDatabase.OpenReadOnlyAsync(database.Path, cancellationToken);
        var profiles = new List<TableProfile>(schema.Tables.Count);
        foreach (var table in schema.Tables)
        {
            var columns = new List<ColumnProfile>(table.Columns.Count);
            foreach (var column in table.Columns)
            {
                columns.Add(await ProfileColumnAsync(connection, table, column, cancellationToken));
            }

            profiles.Add(new TableProfile(table.Name, table.RowCount, columns));
        }

        return profiles;
    }

    private static async Task<ColumnProfile> ProfileColumnAsync(
        SqliteConnection connection,
        TableInfo table,
        ColumnInfo column,
        CancellationToken cancellationToken)
    {
        var t = SqliteDatabase.Quote(table.Name);
        var c = SqliteDatabase.Quote(column.Name);
        var textValue = $"CASE WHEN typeof({c}) <> 'blob' THEN {c} END";

        long nulls;
        long distinct;
        string? min;
        string? max;
        await using (var stats = SqliteDatabase.CreateCommand(
            connection,
            $"SELECT COUNT(*) - COUNT({c}), COUNT(DISTINCT {c}), CAST(MIN({textValue}) AS TEXT), CAST(MAX({textValue}) AS TEXT) FROM {t};"))
        await using (var reader = await stats.ExecuteReaderAsync(cancellationToken))
        {
            await reader.ReadAsync(cancellationToken);
            nulls = reader.GetInt64(NullsOrdinal);
            distinct = reader.GetInt64(DistinctOrdinal);
            min = reader.IsDBNull(MinOrdinal) ? null : Truncate(reader.GetString(MinOrdinal));
            max = reader.IsDBNull(MaxOrdinal) ? null : Truncate(reader.GetString(MaxOrdinal));
        }

        var topValues = await ReadStringsAsync(
            connection,
            $"SELECT CAST({c} AS TEXT) FROM {t} WHERE {c} IS NOT NULL AND typeof({c}) <> 'blob' GROUP BY {c} ORDER BY COUNT(*) DESC, 1 LIMIT {TopValueCount};",
            cancellationToken);
        var sample = await ReadStringsAsync(
            connection,
            $"SELECT DISTINCT CAST({c} AS TEXT) FROM {t} WHERE {c} IS NOT NULL AND typeof({c}) <> 'blob' ORDER BY 1 LIMIT {PatternSampleSize};",
            cancellationToken);

        var nullRatio = table.RowCount == 0 ? 0 : (double)nulls / table.RowCount;
        return new ColumnProfile(
            column.Name,
            Math.Round(nullRatio, RatioDecimals),
            distinct,
            min,
            max,
            [.. topValues.Select(Truncate)],
            ValuePatternClassifier.Classify(column.Name, column.IsPrimaryKey, sample));
    }

    private static async Task<List<string>> ReadStringsAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = SqliteDatabase.CreateCommand(connection, sql);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var values = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
        {
            values.Add(reader.IsDBNull(0) ? string.Empty : reader.GetString(0));
        }

        return values;
    }

    private static string Truncate(string value) =>
        value.Length <= MaxValueLength ? value : value[..MaxValueLength] + Ellipsis;
}
