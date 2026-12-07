using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Guided;

namespace TablesToMeaning.Application.Querying;

/// <summary>A session ready for step 5: its world, the sample's questions and precomputed traces.</summary>
/// <param name="Workspace">The session.</param>
/// <param name="Schema">Its schema.</param>
/// <param name="Notes">Walkthrough quality notes.</param>
/// <param name="World">The world of its decisions.</param>
/// <param name="Questions">The sample's questions, if any.</param>
/// <param name="Precomputed">The sample's precomputed traces, if any.</param>
public sealed record QuerySession(SessionWorkspace Workspace, SessionSchema Schema, IReadOnlyList<QualityNote> Notes, QueryWorld World, SampleQuestions? Questions, PrecomputedQueries? Precomputed)
{
    /// <summary>Gets the sample, if the session was created from one.</summary>
    public string? SampleId => Workspace.SampleId;
}

/// <summary>The query services and how a world is built for a session.</summary>
/// <param name="Answering">Answers questions.</param>
/// <param name="Resolver">Resolves stored traces.</param>
/// <param name="Gold">Gold results.</param>
/// <param name="Guard">The SQL guard.</param>
/// <param name="GuardSettings">Guard limits.</param>
/// <param name="Settings">Pipeline settings (ontology namespace).</param>
public sealed record QueryServices(QuestionAnsweringService Answering, TraceResolver Resolver, GoldAnswers Gold, ISqlGuardedExecutor Guard, SqlGuardSettings GuardSettings, PipelineSettings Settings)
{
    /// <summary>Builds the world of a session for a set of decisions.</summary>
    /// <param name="session">The session.</param>
    /// <param name="state">The decisions.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The world.</returns>
    public Task<QueryWorld> BuildWorldAsync(QuerySession session, GuidedSessionState state, CancellationToken cancellationToken) =>
        BuildWorldAsync(session.Workspace, session.Schema, state, session.Notes, cancellationToken);

    /// <summary>Builds the world of a session for a set of decisions.</summary>
    /// <param name="workspace">The session.</param>
    /// <param name="schema">Its schema.</param>
    /// <param name="state">The decisions.</param>
    /// <param name="notes">Walkthrough quality notes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The world.</returns>
    public Task<QueryWorld> BuildWorldAsync(SessionWorkspace workspace, SessionSchema schema, GuidedSessionState state, IReadOnlyList<QualityNote> notes, CancellationToken cancellationToken) =>
        QueryWorldBuilder.BuildAsync(Guard, GuardSettings.Timeout, new QueryWorldInput(schema.Schema, state, workspace.DatabasePath, Settings.NamespaceFor(workspace.SampleId ?? workspace.Id.Value), notes), cancellationToken);

    /// <summary>Adds the verdict of a ready-made question to a trace view.</summary>
    /// <param name="session">The session.</param>
    /// <param name="world">The world the trace belongs to.</param>
    /// <param name="question">The question, or null for free text.</param>
    /// <param name="view">The view.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The view with its verdict.</returns>
    public async Task<TraceView?> WithVerdictAsync(QuerySession session, QueryWorld world, SampleQuestion? question, TraceView? view, CancellationToken cancellationToken) =>
        view is null || question is null || session.SampleId is null
            ? view
            : view with { Verdict = await Gold.VerdictAsync(Answering, world, session.SampleId, question, view.Trace, cancellationToken) };
}

/// <summary>Loads sessions for step 5 and 6: the pipeline finished and step 4 completed.</summary>
public sealed class QuerySessions(ISessionStore store, IQuestionCatalog catalog, IWalkthroughRepository walkthroughs, QueryServices services)
{
    /// <summary>Loads a session.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The session, or why it is not available.</returns>
    public Task<(GuidedOutcome Outcome, QuerySession? Session)> LoadAsync(SessionId sessionId, CancellationToken cancellationToken) =>
        LoadAsync(sessionId, GuidedStepKind.DefineMetrics, cancellationToken);

    /// <summary>Loads a session once a given step is completed (the user's agent may ask from step 3 on, without metrics).</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="requiredStep">The step that must be completed.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The session, or why it is not available.</returns>
    public async Task<(GuidedOutcome Outcome, QuerySession? Session)> LoadAsync(SessionId sessionId, GuidedStepKind requiredStep, CancellationToken cancellationToken)
    {
        var (outcome, workspace, schema, state) = await FindAsync(sessionId, requiredStep, cancellationToken);
        if (outcome != GuidedOutcome.Ok)
        {
            return (outcome, null);
        }

        var sampleId = workspace!.SampleId;
        var notes = (sampleId is null ? null : walkthroughs.Find(sampleId))?.QualityNotes ?? [];
        var world = await services.BuildWorldAsync(workspace, schema!, state!, notes, cancellationToken);
        return (GuidedOutcome.Ok, new QuerySession(workspace, schema!, notes, world, sampleId is null ? null : catalog.Find(sampleId), sampleId is null ? null : catalog.Precomputed(sampleId)));
    }

    /// <summary>Reads the questions asked so far.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The history, most recent last.</returns>
    public async Task<List<AnswerView>> HistoryAsync(SessionId sessionId, CancellationToken cancellationToken) =>
        await store.ReadArtifactAsync<List<AnswerView>>(sessionId, SessionArtifact.Queries, cancellationToken) ?? [];

    /// <summary>Stores the history, keeping the most recent questions.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="history">The history.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    public Task SaveHistoryAsync(SessionId sessionId, List<AnswerView> history, CancellationToken cancellationToken) =>
        store.WriteArtifactAsync(sessionId, SessionArtifact.Queries, history.TakeLast(QueryService.MaxHistory).ToList(), cancellationToken);

    private async Task<(GuidedOutcome Outcome, SessionWorkspace? Workspace, SessionSchema? Schema, GuidedSessionState? State)> FindAsync(SessionId sessionId, GuidedStepKind requiredStep, CancellationToken cancellationToken)
    {
        var workspace = await store.FindAsync(sessionId, cancellationToken);
        if (workspace is null)
        {
            return (GuidedOutcome.SessionNotFound, null, null, null);
        }

        var schema = workspace.Status == SessionStatus.Completed ? await store.ReadArtifactAsync<SessionSchema>(sessionId, SessionArtifact.Schema, cancellationToken) : null;
        var state = await store.ReadArtifactAsync<GuidedSessionState>(sessionId, SessionArtifact.Guided, cancellationToken);
        if (schema is null || state is null)
        {
            return (GuidedOutcome.NotReady, null, null, null);
        }

        return state.IsCompleted(requiredStep)
            ? (GuidedOutcome.Ok, workspace, schema, state)
            : (GuidedOutcome.StepNotAvailable, null, null, null);
    }
}

/// <summary>Who pays for a model call: a key the user brings, or the server's model within the client's quota.</summary>
/// <param name="UserKey">A key for this request only (never stored or logged).</param>
/// <param name="ClientAddress">The client's address (quota).</param>
public sealed record ModelAccess(string? UserKey, string ClientAddress)
{
    /// <summary>Gets a value indicating whether the server's model and quota are used.</summary>
    public bool UsesQuota => string.IsNullOrWhiteSpace(UserKey);
}

/// <summary>Answers questions with a model, after checking the key or taking a question from the quota.</summary>
public sealed class ModelAnswers(ILlmClientFactory clients, IQueryQuota quota, QuestionAnsweringService answering)
{
    /// <summary>How free text can be asked by a client.</summary>
    /// <param name="clientAddress">The client's address.</param>
    /// <returns>The status.</returns>
    public FreeTextStatus FreeText(string clientAddress)
    {
        var status = quota.Status(clientAddress);
        return status.Enabled && clients.Configured is not null ? new FreeTextStatus(true, status.Remaining, status.Limit) : new FreeTextStatus(false, null, null);
    }

    /// <summary>Answers with the ontology and, when asked, with the CREATE TABLE statements only.</summary>
    /// <param name="world">The world.</param>
    /// <param name="question">The question.</param>
    /// <param name="ablation">Also answer schema-only.</param>
    /// <param name="access">Key or quota.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The traces, or why no model could answer.</returns>
    public async Task<(TraceView? Ontology, TraceView? SchemaOnly, GuidedOutcome? Failure)> AnswerAsync(QueryWorld world, string question, bool ablation, ModelAccess access, CancellationToken cancellationToken)
    {
        var (client, failure) = Open(access);
        if (client is null)
        {
            return (null, null, failure);
        }

        try
        {
            var ontology = await answering.AnswerAsync(world, question, QueryCondition.Ontology, client, cancellationToken);
            var schemaOnly = ablation ? await answering.AnswerAsync(world, question, QueryCondition.SchemaOnly, client, cancellationToken) : null;
            return (Live(ontology), schemaOnly is null ? null : Live(schemaOnly), null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Release(access);
            return (null, null, GuidedOutcome.ProviderFailed);
        }
        finally
        {
            (client as IDisposable)?.Dispose();
        }
    }

    private (ILlmClient? Client, GuidedOutcome? Failure) Open(ModelAccess access)
    {
        if (access.UsesQuota && (clients.Configured is null || !quota.Status(access.ClientAddress).Enabled))
        {
            return (null, GuidedOutcome.ProviderUnavailable);
        }

        if (access.UsesQuota && !quota.TryAcquire(access.ClientAddress))
        {
            return (null, GuidedOutcome.QuotaExceeded);
        }

        var client = clients.Create(access.UsesQuota ? null : access.UserKey, null);
        if (client is null)
        {
            Release(access);
        }

        return (client, client is null ? GuidedOutcome.ProviderUnavailable : null);
    }

    private void Release(ModelAccess access)
    {
        if (access.UsesQuota)
        {
            quota.Release(access.ClientAddress);
        }
    }

    private static TraceView Live(QueryTrace trace) => new(trace, TraceFreshness.Live, [], null);
}
