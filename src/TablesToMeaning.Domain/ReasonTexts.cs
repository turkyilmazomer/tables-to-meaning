using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace TablesToMeaning.Domain;

/// <summary>One reason a rule gives, as a code and parameters; the UI words it from its resources (<c>reason.{code}</c>).</summary>
/// <param name="Code">Reason code, for example <c>classify.linkTable</c>.</param>
/// <param name="Parameters">Values for the placeholders.</param>
public sealed record RuleReason(string Code, IReadOnlyDictionary<string, string> Parameters)
{
    /// <summary>Creates a reason.</summary>
    /// <param name="code">The code.</param>
    /// <param name="parameters">Name and value pairs.</param>
    /// <returns>The reason.</returns>
    public static RuleReason Of(string code, params (string Name, string Value)[] parameters) =>
        new(code, parameters.ToDictionary(parameter => parameter.Name, parameter => parameter.Value, StringComparer.Ordinal));

    /// <summary>Gets the English text (for RDF provenance and exports; the UI uses its own resources).</summary>
    public string Text => ReasonTexts.Text(Code, Parameters);
}

/// <summary>
/// English texts of the reason codes, for what the server writes itself (RDF provenance, exports, prompts). The UI does
/// not use them: it words each code from <c>reason.{code}</c> in its resources, and a test checks that both have the same
/// codes and placeholders.
/// </summary>
public static partial class ReasonTexts
{
    /// <summary>Templates by code; placeholders are <c>{name}</c>.</summary>
    public static readonly FrozenDictionary<string, string> Templates = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["classify.linkTable"] = "The primary key is two foreign keys ({columns}) and there are no other columns.",
        ["classify.enumeration"] = "{rows} rows, one text column ({column}), no outgoing foreign keys, and other tables refer to it.",
        ["classify.concept"] = "{rows} rows and {attributes} attribute column(s): neither a pure link table nor a short value list.",
        ["name.readable"] = "'{table}' is already a readable singular noun.",
        ["name.split"] = "Split '{table}' into words and singularized the last word.",
        ["relationship.nameKept"] = "'{column}' does not end in an id suffix, so its name is kept.",
        ["relationship.nameFromColumn"] = "'{column}' minus its id suffix gives '{stem}'.",
        ["relationship.chain"] = "It references its own table, so it is proposed as transitive (a chain).",
        ["relationship.functional"] = "Each row holds one value, so it is proposed as functional.",
        ["relationship.enumerationTarget"] = "The target {target} is an enumeration, so the range is its concept scheme (R6).",
        ["relationship.linkTable"] = "'{table}' links {from} and {to}: a many-to-many relationship, so neither direction is functional.",
        ["metric.revenue"] = "{table} has a price ({price}) and a quantity ({quantity}): revenue is their product summed over its rows.",
        ["metric.revenueNet"] = "{table} has a price ({price}) and a quantity ({quantity}): revenue is their product summed over its rows, minus {discount}.",
        ["metric.unitsSold"] = "The quantity column {quantity} summed over {table}.",
        ["metric.averageOrderValue"] = "{table} rows belong to a {parent} row: revenue divided by the number of distinct {parent} rows.",
        ["metric.onTime"] = "{column} holds a delay in minutes: the industry counts less than {threshold} minutes late as on time.",
        ["metric.averageDelay"] = "{column} holds a delay in minutes: its average over all rows.",
        ["metric.custom"] = "Added by the user.",
        ["metric.utilization"] = "{count} counts what fills {capacity}: the sum of one divided by the sum of the other.",
        ["fk.declared"] = "Declared FOREIGN KEY on '{table}' ({columns}).",
        ["fk.sameKeyName"] = "Column name matches the primary key '{table}.{key}'.",
        ["fk.tableNamePlusSuffix"] = "Column name is the table name '{table}' plus a key suffix.",
        ["fk.selfReferenceHint"] = "Column name contains the hierarchy hint '{hint}' and its values are keys of the same table.",
        ["fk.valueCoverage"] = "{matched} of {total} non-null values ({percent}) exist in '{table}.{key}'.",
        ["fk.llmProposed"] = "Proposed by {model} (confidence {confidence}): {rationale}",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>The English text of a code with its parameters (unknown placeholders stay as written).</summary>
    /// <param name="code">The code.</param>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The text.</returns>
    public static string Text(string code, IReadOnlyDictionary<string, string> parameters) =>
        Templates.TryGetValue(code, out var template)
            ? PlaceholderRegex().Replace(template, match => parameters.TryGetValue(match.Groups[1].Value, out var value) ? value : match.Value)
            : code;

    /// <summary>The placeholder names of a template.</summary>
    /// <param name="template">The template.</param>
    /// <returns>Names in order of first use.</returns>
    public static IReadOnlyList<string> Placeholders(string template) =>
        [.. PlaceholderRegex().Matches(template).Select(match => match.Groups[1].Value).Distinct(StringComparer.Ordinal)];

    [GeneratedRegex(@"\{(\w+)\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex PlaceholderRegex();
}
