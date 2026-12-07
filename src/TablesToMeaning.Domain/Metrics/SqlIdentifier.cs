using System.Collections.Frozen;

namespace TablesToMeaning.Domain.Metrics;

/// <summary>Quoting of SQLite identifiers.</summary>
public static class SqlIdentifier
{
    /// <summary>Words that cannot be used as bare identifiers in expressions written by the rules.</summary>
    public static readonly FrozenSet<string> Keywords = new[]
    {
        "and", "as", "between", "case", "cast", "collate", "distinct", "else", "end", "escape", "false", "glob", "in",
        "integer", "is", "like", "not", "null", "numeric", "or", "real", "text", "then", "true", "when",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Quotes an identifier with double quotes.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <returns>The quoted identifier.</returns>
    public static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    /// <summary>Quotes an identifier only when it is not a plain word (letters, digits, underscores) or is a keyword.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <returns>The identifier as it should be written in an expression.</returns>
    public static string QuoteIfNeeded(string identifier) =>
        IsPlain(identifier) && !Keywords.Contains(identifier) ? identifier : Quote(identifier);

    /// <summary>Formats a <c>Table.Column</c> reference.</summary>
    /// <param name="table">The table.</param>
    /// <param name="column">The column.</param>
    /// <returns>The reference.</returns>
    public static string Reference(string table, string column) => $"{QuoteIfNeeded(table)}.{QuoteIfNeeded(column)}";

    private static bool IsPlain(string identifier) =>
        identifier.Length > 0
        && (char.IsAsciiLetter(identifier[0]) || identifier[0] == '_')
        && identifier.All(character => char.IsAsciiLetterOrDigit(character) || character == '_');
}
