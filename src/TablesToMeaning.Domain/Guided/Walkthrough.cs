using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Domain.Guided;

/// <summary>Curated answers and explanations for a sample database (the Explore path).</summary>
/// <param name="Database">Sample identifier.</param>
/// <param name="Steps">Steps with their items.</param>
/// <param name="QualityNotes">Notes the quality panel shows next to findings on a column.</param>
public sealed record Walkthrough(string Database, IReadOnlyList<WalkthroughStep> Steps, IReadOnlyList<QualityNote>? QualityNotes = null)
{
    /// <summary>Finds a step.</summary>
    /// <param name="step">The step.</param>
    /// <returns>The step, or <see langword="null"/>.</returns>
    public WalkthroughStep? StepOf(GuidedStepKind step) => Steps.FirstOrDefault(candidate => candidate.Step == step);

    /// <summary>Finds an item.</summary>
    /// <param name="step">The step.</param>
    /// <param name="targetId">The item.</param>
    /// <returns>The item, or <see langword="null"/> when the walkthrough has no note for it.</returns>
    public WalkthroughItem? Find(GuidedStepKind step, string targetId) =>
        StepOf(step)?.Items.FirstOrDefault(item => string.Equals(item.TargetId, targetId, StringComparison.Ordinal));
}

/// <summary>A walkthrough step.</summary>
/// <param name="Step">The step.</param>
/// <param name="Intro">Short introduction shown at the top of the step.</param>
/// <param name="Items">Items.</param>
public sealed record WalkthroughStep(GuidedStepKind Step, string Intro, IReadOnlyList<WalkthroughItem> Items);

/// <summary>The walkthrough's answer and explanation for one item.</summary>
/// <param name="TargetId">The item.</param>
/// <param name="Expected">The expected answer.</param>
/// <param name="Explanation">Why.</param>
/// <param name="DependsOn">Earlier choices the explanation assumes.</param>
/// <param name="Alternatives">Tempting answers the explanation discusses, offered as choices next to the expected one (step 4).</param>
public sealed record WalkthroughItem(
    string TargetId,
    DecisionValue Expected,
    string Explanation,
    IReadOnlyList<WalkthroughAssumption> DependsOn,
    IReadOnlyList<DecisionValue>? Alternatives = null);

/// <summary>A walkthrough note on a data quality finding.</summary>
/// <param name="TargetId">The column (<c>Table.Column</c>).</param>
/// <param name="Explanation">What the finding means in this database.</param>
public sealed record QualityNote(string TargetId, string Explanation);

/// <summary>An earlier choice an explanation assumes: a table role (step 1) or a concept label (step 2).</summary>
/// <param name="Step">The earlier step.</param>
/// <param name="TargetId">The table.</param>
/// <param name="Role">Assumed role (step 1).</param>
/// <param name="Label">Assumed label (step 2).</param>
public sealed record WalkthroughAssumption(GuidedStepKind Step, string TargetId, TableRole? Role, string? Label)
{
    /// <summary>Describes what the user actually chose when it differs from the assumption.</summary>
    /// <param name="state">The guided state.</param>
    /// <returns><see langword="null"/> when the assumption holds; otherwise the user's choice (role name, label, or empty when there is none).</returns>
    public string? Violation(GuidedSessionState state)
    {
        if (Role is { } role)
        {
            var actual = state.RoleOf(TargetId);
            return actual == role ? null : actual.ToString();
        }

        var label = state.NameOf(TargetId)?.Label;
        return string.Equals(label?.Trim(), Label, StringComparison.OrdinalIgnoreCase) ? null : label ?? string.Empty;
    }
}
