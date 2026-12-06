using System.Text;
using System.Text.RegularExpressions;
using OntologyPlayground.Domain.Metrics;
using OntologyPlayground.Domain.Schema;

namespace OntologyPlayground.Domain.Querying;

/// <summary>A certified metric a query may use as <c>{{metric:id}}</c>.</summary>
/// <param name="Id">The metric's item id (for example <c>revenue</c>).</param>
/// <param name="Expression">Its aggregate expression with <c>Table.Column</c> references.</param>
/// <param name="Grain">Its grain table.</param>
public sealed record MacroMetric(string Id, string Expression, string Grain);

/// <summary>A query with its metric macros replaced.</summary>
/// <param name="Sql">The query to run (unchanged when it has no macros); null when <see cref="Error"/> is set.</param>
/// <param name="MetricIds">The metrics it uses, in order of first use.</param>
/// <param name="Error">Why the macros could not be expanded (fed back to the model in a repair round).</param>
public sealed record MacroExpansion(string? Sql, IReadOnlyList<string> MetricIds, string? Error);

/// <summary>
/// Metric macros: a generated query writes <c>{{metric:revenue}}</c> instead of copying the revenue expression, and
/// the server puts the certified expression there, qualified with the aliases the query gives its tables. The ontology
/// stays the only place a metric is defined: when a definition changes, the same query is expanded again without asking
/// a model.
/// </summary>
public static partial class MetricMacros
{
    private const int EscapedQuoteLength = 2;

    /// <summary>The macro for a metric.</summary>
    /// <param name="metricId">The metric id.</param>
    /// <returns><c>{{metric:id}}</c>.</returns>
    public static string Macro(string metricId) => "{{metric:" + metricId + "}}";

    /// <summary>Expands the macros of a query.</summary>
    /// <param name="sql">The query with macros.</param>
    /// <param name="metrics">The certified metrics.</param>
    /// <param name="schema">The schema (to recognize table names).</param>
    /// <returns>The expanded query, or why it could not be expanded.</returns>
    public static MacroExpansion Expand(string sql, IReadOnlyList<MacroMetric> metrics, SchemaModel schema)
    {
        var matches = MacroRegex().Matches(sql);
        if (matches.Count == 0)
        {
            return new MacroExpansion(sql, [], null);
        }

        var byId = metrics.ToDictionary(metric => metric.Id, StringComparer.Ordinal);
        var unknown = matches.Select(match => match.Groups[1].Value).FirstOrDefault(id => !byId.ContainsKey(id));
        if (unknown is not null)
        {
            var known = metrics.Count == 0 ? "none" : string.Join(", ", metrics.Select(metric => metric.Id));
            return Failure($"There is no metric {unknown}. Metrics you can use: {known}.");
        }

        var (tokens, lexError) = MetricExpressionLexer.TokenizeQuery(MacroRegex().Replace(sql, "0"));
        if (lexError is not null)
        {
            return Failure(lexError);
        }

        var references = SqlTableReferences.Find(tokens, schema);
        var expanded = new StringBuilder(sql);
        var used = new List<string>();
        foreach (var match in matches.Reverse())
        {
            var metric = byId[match.Groups[1].Value];
            var (expression, error) = Qualify(metric, references);
            if (error is not null)
            {
                return Failure(error);
            }

            expanded.Remove(match.Index, match.Length).Insert(match.Index, "(" + expression + ")");
            used.Insert(0, metric.Id);
        }

        return new MacroExpansion(expanded.ToString(), [.. used.Distinct(StringComparer.Ordinal)], null);
    }

    /// <summary>Rewrites the expression's table qualifiers to the aliases the query uses; each table must be read exactly once.</summary>
    private static (string? Expression, string? Error) Qualify(MacroMetric metric, IReadOnlyList<SqlTableReference> references)
    {
        var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in MetricReferences.Tables(metric.Expression).Append(metric.Grain).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var matching = references.Where(reference => string.Equals(reference.Table, table, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matching.Count != 1)
            {
                return (null, matching.Count == 0
                    ? $"To use {Macro(metric.Id)}, the query must read {table} in FROM or JOIN."
                    : $"{table} is read more than once, so {Macro(metric.Id)} cannot tell which one to use.");
            }

            aliases[table] = matching[0].Alias;
        }

        return (Requalify(metric.Expression, aliases), null);
    }

    /// <summary>Replaces <c>Table.</c> qualifiers (bare or quoted) with the alias; text literals are left alone.</summary>
    private static string Requalify(string expression, Dictionary<string, string> aliases)
    {
        var result = new StringBuilder();
        var index = 0;
        while (index < expression.Length)
        {
            var (end, name) = ReadName(expression, index);
            if (name is not null && end < expression.Length && expression[end] == '.' && aliases.TryGetValue(name, out var alias))
            {
                result.Append(SqlIdentifier.QuoteIfNeeded(alias));
                index = end;
                continue;
            }

            var next = Math.Max(end, index + 1);
            result.Append(expression, index, next - index);
            index = next;
        }

        return result.ToString();
    }

    /// <summary>Reads a name (bare or quoted) or a text literal at <paramref name="index"/>; returns where it ends and the name, if any.</summary>
    private static (int End, string? Name) ReadName(string text, int index)
    {
        var character = text[index];
        if (character is '\'' or '"' or '`' or '[')
        {
            return ReadQuoted(text, index, character);
        }

        if (!char.IsAsciiLetter(character) && character != '_')
        {
            return (index + 1, null);
        }

        var stop = index;
        while (stop < text.Length && (char.IsAsciiLetterOrDigit(text[stop]) || text[stop] == '_'))
        {
            stop++;
        }

        return (stop, text[index..stop]);
    }

    /// <summary>Reads a quoted name or a text literal (which has no name).</summary>
    private static (int End, string? Name) ReadQuoted(string text, int index, char character)
    {
        var close = character == '[' ? ']' : character;
        var end = QuotedEnd(text, index, close);
        var closed = Math.Min(end + 1, text.Length);
        return character == '\''
            ? (closed, null)
            : (closed, text[(index + 1)..end].Replace(new string(close, EscapedQuoteLength), close.ToString(), StringComparison.Ordinal));
    }

    /// <summary>Index of the closing quote (a doubled quote stands for one character), or the end of the text.</summary>
    private static int QuotedEnd(string text, int index, char close)
    {
        var end = index + 1;
        while (end < text.Length)
        {
            if (text[end] != close)
            {
                end++;
            }
            else if (close != ']' && end + 1 < text.Length && text[end + 1] == close)
            {
                end += EscapedQuoteLength;
            }
            else
            {
                return end;
            }
        }

        return text.Length;
    }

    private static MacroExpansion Failure(string error) => new(null, [], error);

    [GeneratedRegex(@"\{\{\s*metric\s*:\s*([A-Za-z0-9_\-]+)\s*\}\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex MacroRegex();
}
