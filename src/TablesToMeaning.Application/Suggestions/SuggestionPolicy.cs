using System.Collections.Frozen;
using TablesToMeaning.Domain.Guided;

namespace TablesToMeaning.Application.Suggestions;

/// <summary>Which suggestion "show suggestion", Auto mode and the Build-path counter use when both exist.</summary>
public enum StepPolicy
{
    /// <summary>The AI suggestion when its confidence reaches the threshold, otherwise the rule suggestion.</summary>
    LlmFirst,

    /// <summary>
    /// The rule suggestion when a specific rule fired; the AI suggestion (at or above the threshold) when the rule only
    /// gave its default outcome (see <see cref="SuggestionPolicySettings.DefaultRules"/>).
    /// </summary>
    RuleFirst,

    /// <summary>Always the rule suggestion (the AI suggestion is shown for comparison only).</summary>
    RulesOnly,
}

/// <summary>Where an applied suggestion came from.</summary>
public enum SuggestionSource
{
    /// <summary>Deterministic rules.</summary>
    Rule,

    /// <summary>The language model.</summary>
    Llm,
}

/// <summary>Per-step policy (chosen from evaluation.md) and the confidence threshold for <see cref="StepPolicy.LlmFirst"/>.</summary>
/// <param name="ConfidenceThreshold">Minimum AI confidence.</param>
/// <param name="Steps">Policy per step; steps without an entry use <see cref="StepPolicy.LlmFirst"/>.</param>
public sealed record SuggestionPolicySettings(double ConfidenceThreshold, IReadOnlyDictionary<GuidedStepKind, StepPolicy> Steps)
{
    /// <summary>Default threshold until evaluation picks per-step policies.</summary>
    public const double DefaultThreshold = 0.6;

    /// <summary>
    /// Rule outcomes that are defaults rather than evidence: C3 (concept when nothing else fits), N1–N4 (label derived
    /// from the table name) and R1–R3 (name from the target table, functional).
    /// </summary>
    public static FrozenSet<string> DefaultRules { get; } = new[] { "C3", "N1-N4", "R1-R3" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Gets AI-first for every step at the default threshold.</summary>
    public static SuggestionPolicySettings Default { get; } = new(DefaultThreshold, new Dictionary<GuidedStepKind, StepPolicy>());

    /// <summary>Returns the policy of a step.</summary>
    /// <param name="step">The step.</param>
    /// <returns>The policy.</returns>
    public StepPolicy For(GuidedStepKind step) => Steps.TryGetValue(step, out var policy) ? policy : StepPolicy.LlmFirst;
}
