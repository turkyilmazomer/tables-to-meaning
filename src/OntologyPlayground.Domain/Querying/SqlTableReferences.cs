using System.Collections.Frozen;
using OntologyPlayground.Domain.Metrics;
using OntologyPlayground.Domain.Schema;

namespace OntologyPlayground.Domain.Querying;

/// <summary>A table a query reads in a <c>FROM</c> or <c>JOIN</c> clause, and the name the query uses for it.</summary>
/// <param name="Table">The table as declared in the schema.</param>
/// <param name="Alias">The alias, or the table name when it has none.</param>
public sealed record SqlTableReference(string Table, string Alias);

/// <summary>
/// Finds the schema tables a query names after <c>FROM</c> and <c>JOIN</c> (including comma-separated lists) and
/// their aliases. It reads tokens only; subqueries and names that are not schema tables (common table expressions)
/// are skipped. Used to expand metric macros, never to decide what is safe (the SQL guard does that).
/// </summary>
public static class SqlTableReferences
{
    /// <summary>Tokens taken by <c>AS alias</c>.</summary>
    private const int AsAliasLength = 2;

    /// <summary>Words that end a table reference instead of being its alias.</summary>
    private static readonly FrozenSet<string> ClauseWords = new[]
    {
        "join", "left", "right", "full", "inner", "outer", "cross", "natural", "on", "using", "where", "group", "order",
        "having", "limit", "union", "except", "intersect", "window", "indexed", "not", "as",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Finds the table references.</summary>
    /// <param name="tokens">The query's tokens (<see cref="MetricExpressionLexer.TokenizeQuery"/>).</param>
    /// <param name="schema">The schema.</param>
    /// <returns>References in query order.</returns>
    public static IReadOnlyList<SqlTableReference> Find(IReadOnlyList<MetricToken> tokens, SchemaModel schema)
    {
        var references = new List<SqlTableReference>();
        var index = 0;
        while (index < tokens.Count)
        {
            var keyword = tokens[index];
            index++;
            if (keyword.Kind == MetricTokenKind.Identifier && (Is(keyword, "from") || Is(keyword, "join")))
            {
                index = ReadList(tokens, index, schema, references, allowComma: Is(keyword, "from"));
            }
        }

        return references;
    }

    /// <summary>Reads one table reference (or a comma-separated list after FROM); returns the index after it.</summary>
    private static int ReadList(IReadOnlyList<MetricToken> tokens, int index, SchemaModel schema, List<SqlTableReference> references, bool allowComma)
    {
        while (index < tokens.Count && IsName(tokens[index]))
        {
            var table = schema.FindTable(tokens[index].Value);
            var (alias, next) = ReadAlias(tokens, index + 1);
            index = next;
            if (table is not null)
            {
                references.Add(new SqlTableReference(table.Name, alias ?? table.Name));
            }

            if (!allowComma || !IsSymbol(tokens, index, ","))
            {
                break;
            }

            index++;
        }

        return index;
    }

    /// <summary>Reads <c>AS alias</c> or a bare alias after a table name; returns the alias (or null) and the next index.</summary>
    private static (string? Alias, int Next) ReadAlias(IReadOnlyList<MetricToken> tokens, int index)
    {
        if (index >= tokens.Count || !IsName(tokens[index]))
        {
            return (null, index);
        }

        var token = tokens[index];
        if (token.Kind == MetricTokenKind.Identifier && Is(token, "as"))
        {
            return index + 1 < tokens.Count && IsName(tokens[index + 1]) ? (tokens[index + 1].Value, index + AsAliasLength) : (null, index);
        }

        return token.Kind == MetricTokenKind.Identifier && ClauseWords.Contains(token.Value) ? (null, index) : (token.Value, index + 1);
    }

    private static bool IsSymbol(IReadOnlyList<MetricToken> tokens, int index, string symbol) =>
        index < tokens.Count && tokens[index] is { Kind: MetricTokenKind.Symbol } token && token.Value == symbol;

    private static bool Is(MetricToken token, string word) => string.Equals(token.Value, word, StringComparison.OrdinalIgnoreCase);

    private static bool IsName(MetricToken token) => token.Kind is MetricTokenKind.Identifier or MetricTokenKind.QuotedIdentifier;
}
