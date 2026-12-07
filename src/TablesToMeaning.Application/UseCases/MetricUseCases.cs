using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Guided;

namespace TablesToMeaning.Application.UseCases;

/// <summary>Computes a metric definition without saving it, so the user sees the value and the query first.</summary>
public sealed class CheckMetric(GuidedSessionService guided)
{
    /// <summary>Checks the definition.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="grain">The grain table.</param>
    /// <param name="expression">The expression.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The value and query, or why there is none.</returns>
    public Task<GuidedResult<MetricCheck>> ExecuteAsync(SessionId sessionId, string grain, string expression, CancellationToken cancellationToken) =>
        guided.CheckMetricAsync(sessionId, grain, expression, cancellationToken);
}

/// <summary>Adds a metric of the user's own to step 4; it is certified like the others but not scored.</summary>
public sealed class AddMetric(GuidedSessionService guided)
{
    /// <summary>Adds the metric.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="metric">The definition.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The new item, or a failure.</returns>
    public Task<GuidedResult<StepItemView>> ExecuteAsync(SessionId sessionId, MetricValue metric, CancellationToken cancellationToken) =>
        guided.AddMetricAsync(sessionId, metric, cancellationToken);
}
