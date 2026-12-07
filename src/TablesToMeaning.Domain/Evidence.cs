namespace TablesToMeaning.Domain;

/// <summary>A single piece of evidence supporting a fact.</summary>
/// <param name="Kind">Machine-readable evidence kind, for example <c>declared-foreign-key</c> or <c>value-coverage</c>.</param>
/// <param name="Description">Human-readable explanation.</param>
/// <param name="Value">Optional numeric value (for example a coverage ratio between 0 and 1).</param>
/// <param name="Code">Reason code the UI words from its resources (<c>reason.{code}</c>); null for free text such as a model's.</param>
/// <param name="Parameters">Values for the code's placeholders.</param>
public sealed record Evidence(string Kind, string Description, double? Value = null, string? Code = null, IReadOnlyDictionary<string, string>? Parameters = null)
{
    /// <summary>Evidence worded from a reason code: the English text for the server, the code and parameters for the UI.</summary>
    /// <param name="kind">Evidence kind.</param>
    /// <param name="reason">The reason.</param>
    /// <param name="value">Optional numeric value.</param>
    /// <returns>The evidence.</returns>
    public static Evidence Coded(string kind, RuleReason reason, double? value = null) => new(kind, reason.Text, value, reason.Code, reason.Parameters);
}
