namespace TablesToMeaning.Domain.Guided;

/// <summary>A proposed answer for one item, with the rule and evidence behind it.</summary>
/// <param name="Id">Stable identifier (<c>{step}:{target}</c>).</param>
/// <param name="Step">The step.</param>
/// <param name="TargetId">The item.</param>
/// <param name="ProposedValue">The proposed answer.</param>
/// <param name="Provenance">Kind <see cref="ProvenanceKind.Suggested"/>; the first evidence names the rule.</param>
public sealed record Suggestion(string Id, GuidedStepKind Step, string TargetId, DecisionValue ProposedValue, Provenance Provenance)
{
    /// <summary>Gets the rule identifier (for example <c>C1</c>).</summary>
    public string Rule => Provenance.Evidence.Count > 0 ? Provenance.Evidence[0].Kind : string.Empty;
}
