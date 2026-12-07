namespace TablesToMeaning.Domain.Guided.Rules;

/// <summary>The value a rule proposes, with the rule's identifier and a human-readable reason.</summary>
/// <param name="Value">Proposed answer.</param>
/// <param name="RuleId">Rule identifier (for example <c>C1</c>, <c>N1</c>, <c>R4</c>).</param>
/// <param name="Reasons">Why the rule fired, as reason codes with the table's facts.</param>
public sealed record RuleOutcome(DecisionValue Value, string RuleId, IReadOnlyList<RuleReason> Reasons)
{
    /// <summary>Gets the reasons as one English text.</summary>
    public string Reason => string.Join(' ', Reasons.Select(reason => reason.Text));
}
