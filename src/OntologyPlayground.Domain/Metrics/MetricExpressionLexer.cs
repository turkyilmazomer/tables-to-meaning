using System.Text;

namespace OntologyPlayground.Domain.Metrics;

/// <summary>Kinds of tokens in a metric expression.</summary>
public enum MetricTokenKind
{
    /// <summary>A bare identifier (function, keyword, table or column).</summary>
    Identifier,

    /// <summary>A quoted identifier (<c>"…"</c>, <c>[…]</c> or <c>`…`</c>).</summary>
    QuotedIdentifier,

    /// <summary>A numeric literal.</summary>
    Number,

    /// <summary>A text literal (<c>'…'</c>).</summary>
    Text,

    /// <summary>An operator or punctuation.</summary>
    Symbol,
}

/// <summary>A token of a metric expression.</summary>
/// <param name="Kind">Token kind.</param>
/// <param name="Value">Identifier name without quotes, literal text, or the symbol.</param>
public sealed record MetricToken(MetricTokenKind Kind, string Value);

/// <summary>
/// Splits a metric expression into tokens. It only needs to find <c>Table.Column</c> references reliably; the SQL guard
/// decides what may run. Comments and statement separators are rejected here so an expression stays one expression.
/// <see cref="TokenizeQuery"/> reads a whole generated query instead (comments skipped, more symbols), to find its
/// table references.
/// </summary>
public static class MetricExpressionLexer
{
    /// <summary>Longest accepted expression.</summary>
    public const int MaxLength = 1000;

    /// <summary>Longest query <see cref="TokenizeQuery"/> reads.</summary>
    public const int MaxQueryLength = 20_000;

    private const string Symbols = ".,()+-*/%<>=!|";
    private const string QuerySymbols = Symbols + ";:?@$&~^{}";
    private const int EscapedQuoteLength = 2;

    /// <summary>Opening quote → closing quote and token kind.</summary>
    private static readonly Dictionary<char, (char Close, MetricTokenKind Kind)> Quotes = new()
    {
        ['\''] = ('\'', MetricTokenKind.Text),
        ['"'] = ('"', MetricTokenKind.QuotedIdentifier),
        ['`'] = ('`', MetricTokenKind.QuotedIdentifier),
        ['['] = (']', MetricTokenKind.QuotedIdentifier),
    };

    /// <summary>Tokenizes an expression.</summary>
    /// <param name="expression">The expression.</param>
    /// <returns>The tokens, or an error message.</returns>
    public static (IReadOnlyList<MetricToken> Tokens, string? Error) Tokenize(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return ([], "Enter an expression.");
        }

        if (expression.Length > MaxLength)
        {
            return ([], $"Keep the expression under {MaxLength} characters.");
        }

        if (expression.Contains("--", StringComparison.Ordinal) || expression.Contains("/*", StringComparison.Ordinal))
        {
            return ([], "Comments are not allowed in an expression.");
        }

        return Scan(expression, query: false);
    }

    /// <summary>Tokenizes a whole query: comments are skipped and statement punctuation is a symbol.</summary>
    /// <param name="sql">The query.</param>
    /// <returns>The tokens, or an error message.</returns>
    public static (IReadOnlyList<MetricToken> Tokens, string? Error) TokenizeQuery(string sql) =>
        sql.Length > MaxQueryLength ? ([], $"Keep the query under {MaxQueryLength} characters.") : Scan(sql, query: true);

    private static (IReadOnlyList<MetricToken> Tokens, string? Error) Scan(string text, bool query)
    {
        var tokens = new List<MetricToken>();
        var index = 0;
        while (index < text.Length)
        {
            var (token, next, error) = query ? ReadQuery(text, index) : Read(text, index);
            if (error is not null)
            {
                return ([], error);
            }

            if (token is not null)
            {
                tokens.Add(token);
            }

            index = next;
        }

        return (tokens, null);
    }

    private static (MetricToken? Token, int Next, string? Error) Read(string text, int index)
    {
        var character = text[index];
        if (char.IsWhiteSpace(character))
        {
            return (null, index + 1, null);
        }

        if (Quotes.TryGetValue(character, out var quote))
        {
            return ReadQuoted(text, index, quote.Close, quote.Kind);
        }

        return character == ';' ? (null, index, "Write a single expression without ';'.") : ReadPlain(text, index, Symbols);
    }

    private static (MetricToken? Token, int Next, string? Error) ReadQuery(string text, int index)
    {
        if (text.AsSpan(index).StartsWith("--", StringComparison.Ordinal))
        {
            var end = text.IndexOf('\n', index);
            return (null, end < 0 ? text.Length : end + 1, null);
        }

        if (text.AsSpan(index).StartsWith("/*", StringComparison.Ordinal))
        {
            var end = text.IndexOf("*/", index + EscapedQuoteLength, StringComparison.Ordinal);
            return end < 0 ? (null, index, "A comment is missing its closing */.") : (null, end + EscapedQuoteLength, null);
        }

        var character = text[index];
        if (char.IsWhiteSpace(character))
        {
            return (null, index + 1, null);
        }

        return Quotes.TryGetValue(character, out var quote) ? ReadQuoted(text, index, quote.Close, quote.Kind) : ReadPlain(text, index, QuerySymbols);
    }

    private static (MetricToken? Token, int Next, string? Error) ReadPlain(string text, int index, string symbols)
    {
        var character = text[index];
        return character switch
        {
            _ when char.IsAsciiDigit(character) => ReadWhile(text, index, MetricTokenKind.Number, c => char.IsAsciiDigit(c) || c == '.'),
            _ when char.IsAsciiLetter(character) || character == '_' => ReadWhile(text, index, MetricTokenKind.Identifier, c => char.IsAsciiLetterOrDigit(c) || c == '_'),
            _ when symbols.Contains(character, StringComparison.Ordinal) => (new MetricToken(MetricTokenKind.Symbol, character.ToString()), index + 1, null),
            _ => (null, index, $"Unexpected character '{character}' in the expression."),
        };
    }

    private static (MetricToken? Token, int Next, string? Error) ReadWhile(string text, int start, MetricTokenKind kind, Func<char, bool> accept)
    {
        var end = start;
        while (end < text.Length && accept(text[end]))
        {
            end++;
        }

        return (new MetricToken(kind, text[start..end]), end, null);
    }

    /// <summary>Reads a quoted literal or identifier; a doubled closing quote stands for one quote character.</summary>
    private static (MetricToken? Token, int Next, string? Error) ReadQuoted(string text, int start, char close, MetricTokenKind kind)
    {
        var value = new StringBuilder();
        var index = start + 1;
        while (index < text.Length)
        {
            if (text[index] != close)
            {
                value.Append(text[index]);
                index++;
                continue;
            }

            if (close != ']' && index + 1 < text.Length && text[index + 1] == close)
            {
                value.Append(close);
                index += EscapedQuoteLength;
                continue;
            }

            return (new MetricToken(kind, value.ToString()), index + 1, null);
        }

        return (null, start, kind == MetricTokenKind.Text ? "A text value is missing its closing quote." : "A quoted name is missing its closing quote.");
    }
}
