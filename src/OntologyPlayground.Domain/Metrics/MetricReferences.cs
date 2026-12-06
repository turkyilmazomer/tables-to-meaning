namespace OntologyPlayground.Domain.Metrics;

/// <summary>Finds the tables a metric expression refers to through its <c>Table.Column</c> references.</summary>
public static class MetricReferences
{
    private const int ColumnOffset = 2;

    /// <summary>Lists the tables of the expression's qualified column references, in order of first use.</summary>
    /// <param name="expression">The expression.</param>
    /// <returns>Table names as written (without quotes); empty when the expression cannot be tokenized.</returns>
    public static IReadOnlyList<string> Tables(string expression)
    {
        var (tokens, error) = MetricExpressionLexer.Tokenize(expression);
        if (error is not null)
        {
            return [];
        }

        var tables = new List<string>();
        for (var index = 0; index + ColumnOffset < tokens.Count; index++)
        {
            if (IsName(tokens[index])
                && tokens[index + 1] is { Kind: MetricTokenKind.Symbol, Value: "." }
                && IsName(tokens[index + ColumnOffset])
                && !tables.Contains(tokens[index].Value, StringComparer.OrdinalIgnoreCase))
            {
                tables.Add(tokens[index].Value);
            }
        }

        return tables;
    }

    private static bool IsName(MetricToken token) => token.Kind is MetricTokenKind.Identifier or MetricTokenKind.QuotedIdentifier;
}
