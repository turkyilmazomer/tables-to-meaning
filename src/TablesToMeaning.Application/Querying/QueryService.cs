using System.Globalization;
using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Querying;

/// <summary>A ready-made question as listed.</summary>
/// <param name="Id">Question id.</param>
/// <param name="Question">The question.</param>
/// <param name="Expect">Answer or refuse.</param>
/// <param name="Precomputed">Its traces are precomputed (answered without a model).</param>
/// <param name="Uses">What it tests.</param>
public sealed record QuestionItem(string Id, string Question, QuestionExpectation Expect, bool Precomputed, string? Uses);

/// <summary>How free-text questions can be asked in this session.</summary>
/// <param name="ServerModel">The server answers them with its own model, within the quota.</param>
/// <param name="Remaining">Questions left today on the server's model (null when it does not answer them).</param>
/// <param name="Limit">Questions per day on the server's model.</param>
public sealed record FreeTextStatus(bool ServerModel, int? Remaining, int? Limit);

/// <summary>A question asked in this session.</summary>
/// <param name="Id">Id within the session.</param>
/// <param name="QuestionId">The ready-made question, if it is one.</param>
/// <param name="Question">The question.</param>
/// <param name="Ontology">The answer with the ontology.</param>
/// <param name="SchemaOnly">The answer with the CREATE TABLE statements only, when asked for.</param>
/// <param name="AskedAt">When.</param>
/// <param name="Source">Who asked: null for the app, <see cref="AgentSource"/> for the user's own agent through MCP.</param>
public sealed record AnswerView(string Id, string? QuestionId, string Question, TraceView Ontology, TraceView? SchemaOnly, DateTimeOffset AskedAt, string? Source = null)
{
    /// <summary>The source of questions asked by the user's own agent through the MCP tools.</summary>
    public const string AgentSource = "agent";
}

/// <summary>Step 5: the ready-made questions, the Break it scenarios, how free text works, and the questions asked so far.</summary>
/// <param name="Questions">Ready-made questions.</param>
/// <param name="Scenarios">Break it scenarios.</param>
/// <param name="FreeText">Free-text status.</param>
/// <param name="History">Questions asked in this session, most recent last.</param>
public sealed record QuestionsView(IReadOnlyList<QuestionItem> Questions, IReadOnlyList<BreakScenario> Scenarios, FreeTextStatus FreeText, IReadOnlyList<AnswerView> History);

/// <summary>A question to answer.</summary>
/// <param name="QuestionId">A ready-made question.</param>
/// <param name="Question">A free-text question (when <paramref name="QuestionId"/> is null).</param>
/// <param name="Ablation">Also answer with the CREATE TABLE statements only.</param>
/// <param name="Regenerate">Ask the model even when the question is precomputed (with this session's ontology).</param>
public sealed record AskRequest(string? QuestionId, string? Question, bool Ablation, bool Regenerate);

/// <summary>
/// Step 5. Ready-made questions come from precomputed traces without a model call (their queries run again on the
/// session's database); free-text questions, and ready-made ones asked again with the session's ontology, need a key the
/// user brings or, when the server enables it, a question from the daily quota.
/// </summary>
public sealed class QueryService(QuerySessions sessions, ModelAnswers models, QueryServices services, TimeProvider time)
{
    /// <summary>Longest free-text question.</summary>
    public const int MaxQuestionLength = 300;

    /// <summary>Questions kept in a session's history.</summary>
    public const int MaxHistory = 20;

    /// <summary>Lists step 5's questions.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="clientAddress">The client's address (quota).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The view, or a failure.</returns>
    public async Task<GuidedResult<QuestionsView>> ListAsync(SessionId sessionId, string clientAddress, CancellationToken cancellationToken)
    {
        var (outcome, session) = await sessions.LoadAsync(sessionId, cancellationToken);
        if (session is null)
        {
            return GuidedResult.Failure<QuestionsView>(outcome);
        }

        var items = (session.Questions?.Questions ?? [])
            .Select(question => new QuestionItem(question.Id, question.Question, question.Expect, session.Precomputed?.Find(question.Id) is not null, question.Uses))
            .ToList();
        var history = await sessions.HistoryAsync(sessionId, cancellationToken);
        return GuidedResult.Success(new QuestionsView(items, session.Questions?.Scenarios ?? [], models.FreeText(clientAddress), history));
    }

    /// <summary>Answers a question.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="request">The question.</param>
    /// <param name="access">Key or quota.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The answer, or a failure.</returns>
    public async Task<GuidedResult<AnswerView>> AskAsync(SessionId sessionId, AskRequest request, ModelAccess access, CancellationToken cancellationToken)
    {
        var (outcome, session) = await sessions.LoadAsync(sessionId, cancellationToken);
        if (session is null)
        {
            return GuidedResult.Failure<AnswerView>(outcome);
        }

        var (question, text, error) = Resolve(session, request);
        if (error is not null)
        {
            return GuidedResult.Failure<AnswerView>(error.Value.Outcome, error.Value.Message);
        }

        var (ontology, schemaOnly, failure) = await AnswerAsync(session, question, text, request, access, cancellationToken);
        if (failure is { } failed)
        {
            return GuidedResult.Failure<AnswerView>(failed);
        }

        ontology = await services.WithVerdictAsync(session, session.World, question, ontology, cancellationToken);
        schemaOnly = await services.WithVerdictAsync(session, session.World, question, schemaOnly, cancellationToken);
        var history = await sessions.HistoryAsync(sessionId, cancellationToken);
        var answer = new AnswerView(NextId(history), question?.Id, text, ontology!, schemaOnly, time.GetUtcNow());
        history.Add(answer);
        await sessions.SaveHistoryAsync(sessionId, history, cancellationToken);
        return GuidedResult.Success(answer);
    }

    private static (SampleQuestion? Question, string Text, (GuidedOutcome Outcome, string? Message)? Error) Resolve(QuerySession session, AskRequest request)
    {
        if (request.QuestionId is not null)
        {
            var question = session.Questions?.Find(request.QuestionId);
            return question is null ? (null, string.Empty, (GuidedOutcome.ItemNotFound, null)) : (question, question.Question, null);
        }

        var text = request.Question?.Trim() ?? string.Empty;
        return text.Length is 0 or > MaxQuestionLength
            ? (null, text, (GuidedOutcome.InvalidAnswer, $"Ask a question of 1 to {MaxQuestionLength} characters."))
            : (null, text, null);
    }

    /// <summary>Precomputed traces when the question has them (and no new answer is asked for); a model otherwise.</summary>
    private async Task<(TraceView? Ontology, TraceView? SchemaOnly, GuidedOutcome? Failure)> AnswerAsync(
        QuerySession session, SampleQuestion? question, string text, AskRequest request, ModelAccess access, CancellationToken cancellationToken)
    {
        var stored = question is null || request.Regenerate ? null : session.Precomputed?.Find(question.Id);
        if (stored is null)
        {
            return await models.AnswerAsync(session.World, text, request.Ablation, access, cancellationToken);
        }

        var ontology = await services.Resolver.ResolveAsync(stored.Ontology, session.World, cancellationToken);
        var schemaOnly = request.Ablation ? await services.Resolver.ResolveAsync(stored.SchemaOnly, session.World, cancellationToken) : null;
        return (ontology, schemaOnly, null);
    }

    /// <summary>The id of the next question in a session's history.</summary>
    /// <param name="history">The history.</param>
    /// <returns>The id.</returns>
    internal static string NextId(List<AnswerView> history)
    {
        var last = history.Count == 0 ? 0 : history.Max(answer => int.Parse(answer.Id.AsSpan(1), CultureInfo.InvariantCulture));
        return "q" + (last + 1).ToString(CultureInfo.InvariantCulture);
    }
}
