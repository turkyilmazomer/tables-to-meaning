using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Metrics;

/// <summary>A column a metric expression uses.</summary>
/// <param name="Table">Table name as declared in the schema.</param>
/// <param name="Column">Column name as declared in the schema.</param>
public sealed record MetricColumn(string Table, string Column);

/// <summary>The query that computes a metric, ready for the SQL guard.</summary>
/// <param name="Sql">One SELECT returning the value in a single row.</param>
/// <param name="Tables">Tables the query reads (the guard allows only these).</param>
/// <param name="Columns">Columns the expression uses.</param>
public sealed record MetricQuery(string Sql, IReadOnlyList<string> Tables, IReadOnlyList<MetricColumn> Columns);

/// <summary>
/// Turns a metric definition into a query: checks every <c>Table.Column</c> reference against the schema, rejects
/// unqualified columns, plans the joins from the grain table, and composes
/// <c>SELECT (expression) AS value FROM grain LEFT JOIN … LIMIT 2</c>. The limit lets the caller detect expressions
/// that are not aggregates (they return more than one row).
/// </summary>
public static class MetricQueryBuilder
{
    private const string ValueColumn = "value";
    private const int RowsToDetectNonAggregates = 2;
    private const int ColumnOffset = 2;
    private const int ReferenceLength = 3;

    /// <summary>Builds the query.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="state">The guided state (table roles).</param>
    /// <param name="grain">The grain table.</param>
    /// <param name="expression">The aggregate expression.</param>
    /// <returns>The query, or a user-safe error message.</returns>
    public static (MetricQuery? Query, string? Error) Build(SchemaModel schema, GuidedSessionState state, string grain, string expression)
    {
        var grainTable = schema.FindTable(grain.Trim());
        if (grainTable is null || state.RoleOf(grainTable.Name) == TableRole.LinkTable)
        {
            return (null, "Choose a grain: a table that is a concept or an enumeration.");
        }

        var (tokens, lexError) = MetricExpressionLexer.Tokenize(expression);
        if (lexError is not null)
        {
            return (null, lexError);
        }

        var (columns, referenceError) = References(schema, tokens);
        if (referenceError is not null)
        {
            return (null, referenceError);
        }

        var (joins, joinError) = JoinPlanner.Plan(schema, state, grainTable.Name, columns.Select(column => column.Table));
        if (joinError is not null)
        {
            return (null, joinError);
        }

        var joinSql = string.Concat(joins.Select(join =>
            $" LEFT JOIN {SqlIdentifier.Quote(join.ToTable)} ON "
            + string.Join(" AND ", join.FromColumns.Zip(join.ToColumns, (from, to) =>
                $"{SqlIdentifier.Quote(join.FromTable)}.{SqlIdentifier.Quote(from)} = {SqlIdentifier.Quote(join.ToTable)}.{SqlIdentifier.Quote(to)}"))));
        var sql = $"SELECT ({expression.Trim()}) AS {ValueColumn} FROM {SqlIdentifier.Quote(grainTable.Name)}{joinSql} LIMIT {RowsToDetectNonAggregates}";
        var tables = joins.Select(join => join.ToTable).Prepend(grainTable.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return (new MetricQuery(sql, tables, columns), null);
    }

    /// <summary>Finds the <c>Table.Column</c> references; any other identifier that names a column is an unqualified column.</summary>
    private static (List<MetricColumn> Columns, string? Error) References(SchemaModel schema, IReadOnlyList<MetricToken> tokens)
    {
        var columns = new List<MetricColumn>();
        var columnNames = schema.Tables.SelectMany(table => table.Columns.Select(column => column.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var index = 0;
        while (index < tokens.Count)
        {
            if (IsQualified(tokens, index))
            {
                var (column, error) = Resolve(schema, tokens[index].Value, tokens[index + ColumnOffset].Value);
                if (error is not null)
                {
                    return ([], error);
                }

                columns.Add(column!);
                index += ReferenceLength;
                continue;
            }

            if (IsUnqualifiedColumn(tokens, index, columnNames))
            {
                return ([], $"Write columns as Table.Column ({tokens[index].Value} has no table).");
            }

            index++;
        }

        return (columns.Distinct().ToList(), null);
    }

    private static bool IsQualified(IReadOnlyList<MetricToken> tokens, int index) =>
        index + ColumnOffset < tokens.Count
        && IsName(tokens[index])
        && tokens[index + 1] is { Kind: MetricTokenKind.Symbol, Value: "." }
        && IsName(tokens[index + ColumnOffset]);

    private static bool IsUnqualifiedColumn(IReadOnlyList<MetricToken> tokens, int index, HashSet<string> columnNames)
    {
        var token = tokens[index];
        if (!IsName(token) || (index + 1 < tokens.Count && tokens[index + 1] is { Kind: MetricTokenKind.Symbol, Value: "(" }))
        {
            return false;
        }

        return token.Kind == MetricTokenKind.QuotedIdentifier || (columnNames.Contains(token.Value) && !SqlIdentifier.Keywords.Contains(token.Value));
    }

    private static (MetricColumn? Column, string? Error) Resolve(SchemaModel schema, string tableName, string columnName)
    {
        var table = schema.FindTable(tableName);
        var column = table?.FindColumn(columnName);
        return table is null || column is null
            ? (null, $"Unknown column {tableName}.{columnName}.")
            : (new MetricColumn(table.Name, column.Name), null);
    }

    private static bool IsName(MetricToken token) => token.Kind is MetricTokenKind.Identifier or MetricTokenKind.QuotedIdentifier;
}
