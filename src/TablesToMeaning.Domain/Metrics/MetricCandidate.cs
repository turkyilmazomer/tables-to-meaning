using TablesToMeaning.Domain.Guided;

namespace TablesToMeaning.Domain.Metrics;

/// <summary>A metric a rule proposes for step 4.</summary>
/// <param name="Id">Stable item identifier (for example <c>revenue</c>).</param>
/// <param name="RuleId">The rule (MT1–MT6).</param>
/// <param name="Reason">Why the rule proposes it.</param>
/// <param name="Proposal">The proposed definition.</param>
public sealed record MetricCandidate(string Id, string RuleId, RuleReason Reason, MetricValue Proposal);
