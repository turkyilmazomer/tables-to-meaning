using System.Globalization;
using Microsoft.Data.Sqlite;
using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain;
using TablesToMeaning.Domain.Naming;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Infrastructure.Sqlite;

/// <summary>
/// Infers undeclared foreign keys. Every rule needs at least <see cref="CoverageThreshold"/> of a column's non-null
/// values to exist in the target key:
/// <list type="bullet">
/// <item>name rule: the column matches another table's single-column primary key (same key name, or the table name plus
/// <c>id</c>/<c>key</c>/<c>code</c>/<c>no</c>);</item>
/// <item>self-reference rule: the column name carries a hierarchy hint (<see cref="SelfReferenceHints"/>), the values
/// exist in the table's own key, and fewer than half of the rows point to themselves;</item>
/// <item>proposals: references proposed by a language model, checked the same way.</item>
/// </list>
/// </summary>
internal sealed class NameAndCoverageForeignKeyInferrer : IForeignKeyInferrer
{
    /// <summary>Minimum share of non-null values that must exist in the referenced key.</summary>
    public const double CoverageThreshold = 0.95;

    /// <summary>A self-reference is trivial when at least this share of rows points to itself.</summary>
    public const double TrivialSelfReferenceShare = 0.5;

    private const string GenericKeyName = "id";
    private const int RatioDecimals = 4;
    private static readonly string[] KeySuffixes = ["id", "key", "code", "no"];
    private static readonly XsdDatatype[] KeyCompatibleTypes = [XsdDatatype.XsdInteger, XsdDatatype.XsdString, XsdDatatype.XsdDecimal];

    public async Task<IReadOnlyList<ForeignKeyInfo>> InferAsync(IngestedDatabase database, SchemaModel schema, CancellationToken cancellationToken)
    {
        var claimed = ClaimedColumns(schema);
        var targets = SingleKeyTargets(schema);

        await using var connection = await SqliteDatabase.OpenReadOnlyAsync(database.Path, cancellationToken);
        var inferred = new List<ForeignKeyInfo>();
        foreach (var table in schema.Tables)
        {
            foreach (var column in CandidateColumns(table, claimed))
            {
                var found = await FindByNameAsync(connection, table, column, targets, cancellationToken)
                    ?? await FindSelfReferenceAsync(connection, table, column, cancellationToken);
                if (found is not null)
                {
                    inferred.Add(found);
                    claimed.Add((table.Name, column.Name));
                }
            }
        }

        return inferred;
    }

    public async Task<IReadOnlyList<ForeignKeyInfo>> ValidateCandidatesAsync(
        IngestedDatabase database,
        SchemaModel schema,
        IReadOnlyList<ReferenceCandidate> candidates,
        CancellationToken cancellationToken)
    {
        var claimed = ClaimedColumns(schema);
        await using var connection = await SqliteDatabase.OpenReadOnlyAsync(database.Path, cancellationToken);
        var accepted = new List<ForeignKeyInfo>();
        foreach (var candidate in candidates)
        {
            var (table, column, target, key) = Resolve(schema, candidate);
            if (table is null || column is null || target is null || key is null || claimed.Contains((table.Name, column.Name)))
            {
                continue;
            }

            var coverage = await MeasureCoverageAsync(connection, table, column, target, key, cancellationToken);
            if (!coverage.Passes || (ReferenceEquals(table, target) && await IsTrivialSelfReferenceAsync(connection, table, column, key, cancellationToken)))
            {
                continue;
            }

            var proposal = Evidence.Coded(
                "llm-proposed",
                RuleReason.Of("fk.llmProposed", ("model", candidate.Model), ("confidence", candidate.Confidence.ToString("0.00", CultureInfo.InvariantCulture)), ("rationale", candidate.Rationale)),
                Math.Round(candidate.Confidence, RatioDecimals));
            accepted.Add(CreateForeignKey(table, column, target, key, proposal, coverage, "Proposed by a language model and confirmed by value coverage."));
            claimed.Add((table.Name, column.Name));
        }

        return accepted;
    }

    private static HashSet<(string Table, string Column)> ClaimedColumns(SchemaModel schema) =>
        schema.ForeignKeys
            .SelectMany(foreignKey => foreignKey.FromColumns.Select(column => (foreignKey.FromTable, Column: column)))
            .ToHashSet(TableColumnComparer.Instance);

    private static List<Target> SingleKeyTargets(SchemaModel schema) =>
        [.. schema.Tables
            .Select(table => (Table: table, Key: table.GetPrimaryKey()))
            .Where(target => target.Key.Count == 1)
            .Select(target => new Target(target.Table, target.Key[0]))];

    private static IEnumerable<ColumnInfo> CandidateColumns(TableInfo table, HashSet<(string Table, string Column)> claimed)
    {
        var primaryKey = table.GetPrimaryKey();
        return table.Columns.Where(column =>
            !claimed.Contains((table.Name, column.Name))
            && !(primaryKey.Count == 1 && primaryKey[0] == column)
            && KeyCompatibleTypes.Contains(SqlTypeMapper.ToXsd(column.DeclaredType)));
    }

    private static async Task<ForeignKeyInfo?> FindByNameAsync(
        SqliteConnection connection,
        TableInfo table,
        ColumnInfo column,
        List<Target> targets,
        CancellationToken cancellationToken)
    {
        ForeignKeyInfo? best = null;
        var bestCoverage = 0d;
        foreach (var target in targets.Where(target => !ReferenceEquals(target.Table, table)))
        {
            var rule = MatchName(column.Name, target);
            if (rule is null)
            {
                continue;
            }

            var coverage = await MeasureCoverageAsync(connection, table, column, target.Table, target.Key, cancellationToken);
            if (coverage.Passes && coverage.Ratio > bestCoverage)
            {
                bestCoverage = coverage.Ratio;
                best = CreateForeignKey(table, column, target.Table, target.Key, rule, coverage, "No declared foreign key; inferred from the column name and value coverage.");
            }
        }

        return best;
    }

    private static async Task<ForeignKeyInfo?> FindSelfReferenceAsync(SqliteConnection connection, TableInfo table, ColumnInfo column, CancellationToken cancellationToken)
    {
        var key = table.GetPrimaryKey();
        var hint = SelfReferenceHints.Match(column.Name);
        if (key.Count != 1 || hint is null)
        {
            return null;
        }

        var coverage = await MeasureCoverageAsync(connection, table, column, table, key[0], cancellationToken);
        if (!coverage.Passes || await IsTrivialSelfReferenceAsync(connection, table, column, key[0], cancellationToken))
        {
            return null;
        }

        var evidence = Evidence.Coded("self-reference-hint", RuleReason.Of("fk.selfReferenceHint", ("hint", hint)));
        return CreateForeignKey(table, column, table, key[0], evidence, coverage, "No declared foreign key; a self-reference inferred from a hierarchy name hint and value coverage.");
    }

    private static Evidence? MatchName(string columnName, Target target)
    {
        var column = NameNormalizer.Normalize(columnName);
        var key = NameNormalizer.Normalize(target.Key.Name);
        if (key != GenericKeyName && column == key)
        {
            return Evidence.Coded("same-key-name", RuleReason.Of("fk.sameKeyName", ("table", target.Table.Name), ("key", target.Key.Name)));
        }

        var tableName = NameNormalizer.Normalize(target.Table.Name);
        var singular = NameNormalizer.Singularize(tableName);
        var matchesTablePlusSuffix = KeySuffixes.Any(suffix => column == singular + suffix || column == tableName + suffix);
        return matchesTablePlusSuffix
            ? Evidence.Coded("table-name-plus-suffix", RuleReason.Of("fk.tableNamePlusSuffix", ("table", target.Table.Name)))
            : null;
    }

    private static (TableInfo? Table, ColumnInfo? Column, TableInfo? Target, ColumnInfo? Key) Resolve(SchemaModel schema, ReferenceCandidate candidate)
    {
        var table = schema.FindTable(candidate.FromTable);
        var target = schema.FindTable(candidate.ToTable);
        var column = table?.FindColumn(candidate.FromColumn);
        var key = target?.FindColumn(candidate.ToColumn);
        var keyIsUnique = key is not null && (key.IsUnique || target!.GetPrimaryKey() is [var only] && only == key);
        var compatible = column is not null && KeyCompatibleTypes.Contains(SqlTypeMapper.ToXsd(column.DeclaredType));
        return keyIsUnique && compatible ? (table, column, target, key) : (null, null, null, null);
    }

    private static async Task<Coverage> MeasureCoverageAsync(
        SqliteConnection connection,
        TableInfo table,
        ColumnInfo column,
        TableInfo target,
        ColumnInfo key,
        CancellationToken cancellationToken)
    {
        var c = SqliteDatabase.Quote(column.Name);
        var k = SqliteDatabase.Quote(key.Name);
        var sql = $"""
            SELECT COUNT(*), COUNT(r.{k})
            FROM {SqliteDatabase.Quote(table.Name)} AS s
            LEFT JOIN {SqliteDatabase.Quote(target.Name)} AS r ON r.{k} = s.{c}
            WHERE s.{c} IS NOT NULL;
            """;
        await using var command = SqliteDatabase.CreateCommand(connection, sql);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return new Coverage(reader.GetInt64(0), reader.GetInt64(1), target.Name, key.Name);
    }

    private static async Task<bool> IsTrivialSelfReferenceAsync(SqliteConnection connection, TableInfo table, ColumnInfo column, ColumnInfo key, CancellationToken cancellationToken)
    {
        var c = SqliteDatabase.Quote(column.Name);
        var sql = $"SELECT COUNT(*), COUNT(CASE WHEN {c} = {SqliteDatabase.Quote(key.Name)} THEN 1 END) FROM {SqliteDatabase.Quote(table.Name)} WHERE {c} IS NOT NULL;";
        await using var command = SqliteDatabase.CreateCommand(connection, sql);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        var nonNull = reader.GetInt64(0);
        return nonNull > 0 && (double)reader.GetInt64(1) / nonNull >= TrivialSelfReferenceShare;
    }

    private static ForeignKeyInfo CreateForeignKey(TableInfo table, ColumnInfo column, TableInfo target, ColumnInfo key, Evidence reason, Coverage coverage, string rationale)
    {
        var rounded = Math.Round(coverage.Ratio, RatioDecimals);
        var percent = rounded.ToString("P1", CultureInfo.InvariantCulture);
        var evidence = new[]
        {
            reason,
            Evidence.Coded(
                "value-coverage",
                RuleReason.Of("fk.valueCoverage", ("matched", coverage.Matched.ToString(CultureInfo.InvariantCulture)), ("total", coverage.NonNull.ToString(CultureInfo.InvariantCulture)), ("percent", percent), ("table", coverage.TargetTable), ("key", coverage.TargetKey)),
                rounded),
        };

        return new ForeignKeyInfo(
            ForeignKeyInfo.CreateId(table.Name, [column.Name], target.Name, [key.Name]),
            table.Name,
            [column.Name],
            target.Name,
            [key.Name],
            new Provenance(ProvenanceKind.Inferred, rounded, evidence, rationale));
    }

    private sealed record Target(TableInfo Table, ColumnInfo Key);

    private sealed record Coverage(long NonNull, long Matched, string TargetTable, string TargetKey)
    {
        public double Ratio => NonNull == 0 ? 0 : (double)Matched / NonNull;

        public bool Passes => NonNull > 0 && Ratio >= CoverageThreshold;
    }

    private sealed class TableColumnComparer : IEqualityComparer<(string Table, string Column)>
    {
        public static readonly TableColumnComparer Instance = new();

        public bool Equals((string Table, string Column) x, (string Table, string Column) y) =>
            StringComparer.OrdinalIgnoreCase.Equals(x.Table, y.Table) && StringComparer.OrdinalIgnoreCase.Equals(x.Column, y.Column);

        public int GetHashCode((string Table, string Column) obj) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Table), StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Column));
    }
}
