using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TablesToMeaning.Infrastructure.Semantics;

/// <summary>
/// Writes block-style YAML: two spaces per level, LF line ends. A text that YAML could read as something else (a number, a
/// date, <c>yes</c>, a comment) is written as a double-quoted JSON string, which YAML reads the same way.
/// </summary>
internal sealed partial class YamlText
{
    private const int Indent = 2;

    /// <summary>Levels an item's keys sit below their list: one for the dash, one for the keys after it.</summary>
    private const int ItemLevels = 2;

    private static readonly JsonSerializerOptions Quoting = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase) { "true", "false", "yes", "no", "on", "off", "y", "n", "null", "nan", "inf" };

    private readonly StringBuilder _text = new();
    private int _level;
    private bool _item;

    public YamlText Entry(string key, string? value)
    {
        if (value is not null)
        {
            Line($"{key}: {Scalar(value)}");
        }

        return this;
    }

    public YamlText Flag(string key, bool value)
    {
        Line(value ? $"{key}: true" : $"{key}: false");
        return this;
    }

    /// <summary>A list of short texts on one line; nothing when it is empty.</summary>
    public YamlText Texts(string key, IReadOnlyCollection<string> values)
    {
        if (values.Count > 0)
        {
            Line($"{key}: {Flow(values)}");
        }

        return this;
    }

    public YamlText Map(string key, Action<YamlText> content)
    {
        Line(key + ":");
        _level++;
        content(this);
        _level--;
        return this;
    }

    /// <summary>A list of maps; nothing when it is empty.</summary>
    public YamlText Items<T>(string key, IReadOnlyCollection<T> items, Action<YamlText, T> content)
    {
        if (items.Count == 0)
        {
            return this;
        }

        Line(key + ":");
        _level += ItemLevels;
        foreach (var item in items)
        {
            _item = true;
            content(this, item);
        }

        _level -= ItemLevels;
        return this;
    }

    public override string ToString() => _text.ToString();

    internal static string Scalar(string value) =>
        PlainRegex().IsMatch(value) && !Reserved.Contains(value) ? value : JsonSerializer.Serialize(value, Quoting);

    internal static string Flow(IEnumerable<string> values) => $"[{string.Join(", ", values.Select(value => NameRegex().IsMatch(value) && !Reserved.Contains(value) ? value : JsonSerializer.Serialize(value, Quoting)))}]";

    private void Line(string line)
    {
        _text.Append(' ', (_level * Indent) - (_item ? Indent : 0));
        _text.Append(_item ? "- " : string.Empty).Append(line).Append('\n');
        _item = false;
    }

    /// <summary>A letter first, then letters, digits and punctuation YAML never gives a meaning; no space at the end.</summary>
    [GeneratedRegex(@"^[A-Za-z_]([A-Za-z0-9_ .()/*+=<>-]*[A-Za-z0-9_.)])?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex PlainRegex();

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex NameRegex();
}
