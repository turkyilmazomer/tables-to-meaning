namespace TablesToMeaning.Domain.Guided;

/// <summary>The user's answer for one item.</summary>
/// <param name="Step">The step.</param>
/// <param name="TargetId">The item (table name, <c>Table.Column</c> foreign key, or link table name).</param>
/// <param name="Value">The current answer (applied to the ontology).</param>
/// <param name="FirstValue">The first answer; the counter scores this one.</param>
/// <param name="Skipped">The first interaction was "show suggestion" (not scored).</param>
/// <param name="Provenance">UserAccepted, UserEdited or Suggested.</param>
public sealed record Decision(
    GuidedStepKind Step,
    string TargetId,
    DecisionValue Value,
    DecisionValue FirstValue,
    bool Skipped,
    Provenance Provenance);
