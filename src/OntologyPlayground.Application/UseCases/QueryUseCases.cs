using OntologyPlayground.Application.Guided;
using OntologyPlayground.Application.Querying;
using OntologyPlayground.Application.Sessions;
using OntologyPlayground.Domain.Guided;

namespace OntologyPlayground.Application.UseCases;

/// <summary>Lists step 5's ready-made questions, Break it scenarios, free-text status and history.</summary>
public sealed class ListQuestions(QueryService queries)
{
    /// <summary>Reads the list.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="clientAddress">The client's address (quota).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The list, or a failure.</returns>
    public Task<GuidedResult<QuestionsView>> ExecuteAsync(SessionId sessionId, string clientAddress, CancellationToken cancellationToken) =>
        queries.ListAsync(sessionId, clientAddress, cancellationToken);
}

/// <summary>Answers a ready-made question from its precomputed traces, or any question with a model.</summary>
public sealed class AskQuestion(QueryService queries)
{
    /// <summary>Answers the question.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="request">The question.</param>
    /// <param name="access">Key or quota.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The answer, or a failure.</returns>
    public Task<GuidedResult<AnswerView>> ExecuteAsync(SessionId sessionId, AskRequest request, ModelAccess access, CancellationToken cancellationToken) =>
        queries.AskAsync(sessionId, request, access, cancellationToken);
}

/// <summary>Runs a question again with changed decisions (what-if; the session is not changed).</summary>
public sealed class RunBreakIt(BreakItService breakIt)
{
    /// <summary>Runs the what-if.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="request">The question and changes.</param>
    /// <param name="access">Key or quota.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Before and after, or a failure.</returns>
    public Task<GuidedResult<BreakView>> ExecuteAsync(SessionId sessionId, BreakRequest request, ModelAccess access, CancellationToken cancellationToken) =>
        breakIt.BreakAsync(sessionId, request, access, cancellationToken);
}

/// <summary>Removes the mark a change in an earlier step left on an item.</summary>
public sealed class DismissImpactMark(GuidedSessionService guided)
{
    /// <summary>Removes the mark.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="step">The step.</param>
    /// <param name="targetId">The item.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The item, or a failure.</returns>
    public Task<GuidedResult<StepItemView>> ExecuteAsync(SessionId sessionId, GuidedStepKind step, string targetId, CancellationToken cancellationToken) =>
        guided.DismissMarkAsync(sessionId, step, targetId, cancellationToken);
}
