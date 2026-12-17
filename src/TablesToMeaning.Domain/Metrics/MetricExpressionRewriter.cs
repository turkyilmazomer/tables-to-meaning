using System.Text;

namespace TablesToMeaning.Domain.Metrics;

/// <summary>
/// Rewrites the <c>Table.Column</c> references of a metric expression for another semantic layer. Everything else (text
/// literals, functions, operators, spacing) is kept as written.
/// </summary>
public static class MetricExpressionRewriter
{
    private const int EscapedQuoteLength = 2;

    /// <summary>Rewrites every qualified reference.</summary>
    /// <param name="expression">The expression.</param>
    /// <param name="reference">Gets the table and the column as written (without quotes) and returns the new reference.</param>
    /// <returns>The rewritten expression.</returns>
    public static string Rewrite(string expression, Func<string, string, string> reference)
    {
        var result = new StringBuilder();
        var index = 0;
        while (index < expression.Length)
        {
            var (tableEnd, table) = ReadName(expression, index);
            if (table is not null && tableEnd + 1 < expression.Length && expression[tableEnd] == '.'
                && ReadName(expression, tableEnd + 1) is { Name: { } column } found)
            {
                result.Append(reference(table, column));
                index = found.End;
                continue;
            }

            result.Append(expression, index, tableEnd - index);
            index = tableEnd;
        }

        return result.ToString();
    }

    /// <summary>Reads a name (bare or quoted), a text literal or one other character; returns where it ends and the name, if any.</summary>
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

    private static (int End, string? Name) ReadQuoted(string text, int index, char open)
    {
        var close = open == '[' ? ']' : open;
        var value = new StringBuilder();
        var end = index + 1;
        while (end < text.Length)
        {
            if (text[end] != close)
            {
                value.Append(text[end]);
                end++;
            }
            else if (close != ']' && end + 1 < text.Length && text[end + 1] == close)
            {
                value.Append(close);
                end += EscapedQuoteLength;
            }
            else
            {
                return (end + 1, open == '\'' ? null : value.ToString());
            }
        }

        return (text.Length, null);
    }
}
