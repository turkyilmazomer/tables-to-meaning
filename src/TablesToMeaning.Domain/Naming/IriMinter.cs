using System.Globalization;
using System.Text;

namespace TablesToMeaning.Domain.Naming;

/// <summary>
/// Mints unique, Turtle-safe local names (letters, digits, <c>_</c>, <c>-</c>, inner <c>.</c>) from database identifiers.
/// </summary>
public sealed class IriMinter
{
    private const char Separator = '.';
    private readonly HashSet<string> _used = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _usedExact = new(StringComparer.Ordinal);

    /// <summary>Mints a class local name from a table name, for example <c>Order Details</c> → <c>OrderDetails</c>.</summary>
    /// <param name="table">The table name.</param>
    /// <returns>A unique local name.</returns>
    public string ForClass(string table) => Reserve(Sanitize(table));

    /// <summary>Mints a data property local name, for example <c>Track.UnitPrice</c>.</summary>
    /// <param name="classLocalName">The owning class local name.</param>
    /// <param name="column">The column name.</param>
    /// <returns>A unique local name.</returns>
    public string ForDataProperty(string classLocalName, string column) =>
        Reserve(classLocalName + Separator + Sanitize(column));

    /// <summary>Mints an object property local name following the W3C Direct Mapping style, for example <c>InvoiceLine.ref-TrackId</c>.</summary>
    /// <param name="classLocalName">The referencing class local name.</param>
    /// <param name="columns">The referencing columns.</param>
    /// <returns>A unique local name.</returns>
    public string ForObjectProperty(string classLocalName, IEnumerable<string> columns) =>
        Reserve(classLocalName + Separator + "ref-" + string.Join('-', columns.Select(Sanitize)));

    /// <summary>
    /// Mints a local name for a user-named relationship, for example <c>Track.appearsOn</c>. Uniqueness is case-sensitive
    /// (IRIs are), so <c>Employee.reportsTo</c> can sit next to the column-derived <c>Employee.ReportsTo</c>.
    /// </summary>
    /// <param name="classLocalName">The domain class local name.</param>
    /// <param name="name">The relationship name.</param>
    /// <returns>A unique local name.</returns>
    public string ForNamedProperty(string classLocalName, string name) =>
        Reserve(classLocalName + Separator + Sanitize(name), caseSensitive: true);

    /// <summary>Mints the local name of a metric (<c>metric.{item}</c>).</summary>
    /// <param name="itemId">The step 4 item identifier.</param>
    /// <returns>The local name.</returns>
    public string ForMetric(string itemId) => Reserve("metric" + Separator + Sanitize(itemId));

    /// <summary>Removes characters that are not allowed in a local name and guarantees a letter or underscore first.</summary>
    /// <param name="identifier">The raw identifier.</param>
    /// <returns>The sanitized identifier.</returns>
    public static string Sanitize(string identifier)
    {
        var builder = new StringBuilder(identifier.Length);
        foreach (var character in identifier.Where(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
        {
            builder.Append(character);
        }

        if (builder.Length == 0 || !(char.IsAsciiLetter(builder[0]) || builder[0] == '_'))
        {
            builder.Insert(0, '_');
        }

        return builder.ToString();
    }

    private string Reserve(string candidate, bool caseSensitive = false)
    {
        var name = candidate;
        var suffix = 1;
        while (caseSensitive ? _usedExact.Contains(name) : !_used.Add(name))
        {
            suffix++;
            name = candidate + "_" + suffix.ToString(CultureInfo.InvariantCulture);
        }

        _used.Add(name);
        _usedExact.Add(name);
        return name;
    }
}
