using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Guided;

namespace TablesToMeaning.Application.UseCases;

/// <summary>Returns what a client needs to resume a session; the guided flow starts implicitly once the pipeline has completed.</summary>
public sealed class GetSessionOverview(GuidedSessionService guided)
{
    /// <summary>Reads the overview.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The overview or a failure.</returns>
    public Task<GuidedResult<SessionOverview>> ExecuteAsync(SessionId sessionId, CancellationToken cancellationToken) =>
        guided.GetOverviewAsync(sessionId, cancellationToken);
}

/// <summary>Lists a step's items: facts always; suggestions and notes only for answered or skipped items.</summary>
public sealed class GetStepItems(GuidedSessionService guided)
{
    /// <summary>Reads the step.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="step">The step.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The step view or a failure.</returns>
    public Task<GuidedResult<StepView>> ExecuteAsync(SessionId sessionId, GuidedStepKind step, CancellationToken cancellationToken) =>
        guided.GetStepAsync(sessionId, step, cancellationToken);
}

/// <summary>Records the user's answer; the ontology follows the answer, and the suggestion and notes are revealed.</summary>
public sealed class SubmitDecision(GuidedSessionService guided)
{
    /// <summary>Submits the answer.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="step">The step.</param>
    /// <param name="targetId">The item.</param>
    /// <param name="answer">The answer.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The revealed item or a failure.</returns>
    public Task<GuidedResult<StepItemView>> ExecuteAsync(SessionId sessionId, GuidedStepKind step, string targetId, DecisionValue answer, CancellationToken cancellationToken) =>
        guided.SubmitAsync(sessionId, step, targetId, answer, cancellationToken);
}

/// <summary>"Show suggestion": reveals the suggestion without an answer, applies it and marks the item skipped.</summary>
public sealed class RevealSuggestion(GuidedSessionService guided)
{
    /// <summary>Reveals the suggestion.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="step">The step.</param>
    /// <param name="targetId">The item.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The revealed item or a failure.</returns>
    public Task<GuidedResult<StepItemView>> ExecuteAsync(SessionId sessionId, GuidedStepKind step, string targetId, CancellationToken cancellationToken) =>
        guided.RevealAsync(sessionId, step, targetId, cancellationToken);
}

/// <summary>Completes the current step once every item is answered or skipped.</summary>
public sealed class CompleteStep(GuidedSessionService guided)
{
    /// <summary>Completes the step.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="step">The step.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The completed step or a failure.</returns>
    public Task<GuidedResult<StepView>> ExecuteAsync(SessionId sessionId, GuidedStepKind step, CancellationToken cancellationToken) =>
        guided.CompleteAsync(sessionId, step, cancellationToken);
}
