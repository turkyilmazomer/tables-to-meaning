using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Suggestions;

namespace TablesToMeaning.Application.Guided;

/// <summary>Everything a guided operation needs about a session.</summary>
/// <param name="Workspace">The session.</param>
/// <param name="Schema">Schema and profiles.</param>
/// <param name="State">Guided state.</param>
/// <param name="Walkthrough">Walkthrough (Explore path) or null.</param>
/// <param name="Llm">AI suggestions, if any.</param>
/// <param name="MetricValues">Values of metric definitions on this database, by <see cref="MetricEvaluator.Key"/>.</param>
internal sealed record GuidedContext(
    SessionWorkspace Workspace,
    SessionSchema Schema,
    GuidedSessionState State,
    Walkthrough? Walkthrough,
    LlmSuggestionSet? Llm,
    IReadOnlyDictionary<string, MetricCheck>? MetricValues = null)
{
    /// <summary>Fills in the value of a metric definition from the cache (other answers are returned unchanged).</summary>
    /// <param name="value">The answer.</param>
    /// <returns>The answer with its metric value when known.</returns>
    public DecisionValue WithMetricValue(DecisionValue value) =>
        value.Metric is { Result: null } metric && MetricValues is not null && MetricValues.TryGetValue(MetricEvaluator.Key(metric.Grain, metric.Expression), out var check)
            ? value with { Metric = metric with { Result = check.Value } }
            : value;
}
