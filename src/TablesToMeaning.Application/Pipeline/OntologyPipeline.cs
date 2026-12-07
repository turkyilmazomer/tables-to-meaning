using Microsoft.Extensions.Logging;
using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Application.Llm;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Suggestions;

namespace TablesToMeaning.Application.Pipeline;

/// <summary>
/// Runs ingest → schema → profile → foreign key inference → direct mapping → Turtle projection for a session,
/// storing each artifact and publishing stage events.
/// </summary>
public sealed partial class OntologyPipeline(
    PipelineAdapters adapters,
    ISessionStore store,
    ISessionEventFeed events,
    PipelineSettings settings,
    TimeProvider timeProvider,
    ILogger<OntologyPipeline> logger)
{
    private const string UnexpectedFailureMessage = "The pipeline failed unexpectedly. Please try again.";

    /// <summary>Runs the pipeline for a session. Failures are reported as events and in the session status, not thrown.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the run ends.</returns>
    public async Task RunAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        var workspace = await store.FindAsync(sessionId, cancellationToken);
        if (workspace is null)
        {
            LogSessionMissing(sessionId.Value);
            return;
        }

        var run = new Run(sessionId, events, timeProvider);
        await store.SetStatusAsync(sessionId, SessionStatus.Running, cancellationToken);
        try
        {
            await RunStagesAsync(run, workspace, cancellationToken);
            await store.SetStatusAsync(sessionId, SessionStatus.Completed, cancellationToken);
            run.Publish(PipelineEventKind.PipelineCompleted, stage: null);
        }
        catch (DatabaseRejectedException exception)
        {
            await FailAsync(run, exception.Message, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogStageFailed(exception, sessionId.Value, run.CurrentStage);
            await FailAsync(run, UnexpectedFailureMessage, cancellationToken);
        }
    }

    private async Task RunStagesAsync(Run run, SessionWorkspace workspace, CancellationToken cancellationToken)
    {
        var sessionId = workspace.Id;

        var database = await run.StageAsync(
            PipelineStage.Ingest,
            () => adapters.Ingestor.IngestAsync(workspace.DatabasePath, cancellationToken),
            ingested => ("database", Counts(("tables", ingested.TableCount), ("bytes", ingested.FileBytes))));

        var declared = await run.StageAsync(
            PipelineStage.Schema,
            () => adapters.SchemaReader.ReadAsync(database, cancellationToken),
            schema => ("schema", Counts(("tables", schema.Tables.Count), ("declaredForeignKeys", schema.ForeignKeys.Count))));

        var profiles = await run.StageAsync(
            PipelineStage.Profile,
            async () =>
            {
                var result = await adapters.Profiler.ProfileAsync(database, declared, cancellationToken);
                await store.WriteArtifactAsync(sessionId, SessionArtifact.Profiles, result, cancellationToken);
                return result;
            },
            result => ("profiles", Counts(("columns", result.Sum(table => table.Columns.Count)))));

        var inferredSchema = await run.StageAsync(
            PipelineStage.ForeignKeyInference,
            async () =>
            {
                var inferred = await adapters.ForeignKeyInferrer.InferAsync(database, declared, cancellationToken);
                var extended = declared.WithForeignKeys(inferred);
                await store.WriteArtifactAsync(sessionId, SessionArtifact.Schema, new SessionSchema(extended, profiles), cancellationToken);
                return extended;
            },
            extended => ("foreignKeys", Counts(("inferredForeignKeys", extended.ForeignKeys.Count(foreignKey => foreignKey.IsInferred)))));

        var suggestions = await run.StageAsync(
            PipelineStage.Suggestions,
            () => LoadSuggestionsAsync(workspace, database, new SessionSchema(inferredSchema, profiles), cancellationToken),
            result => ("suggestions", Counts(("aiTables", result.Tables), ("aiReferences", result.Accepted))));
        var schema = suggestions.Schema;

        var ontology = await run.StageAsync(
            PipelineStage.DirectMapping,
            async () =>
            {
                var model = DirectMapper.Map(schema, settings.NamespaceFor(workspace.SampleId ?? sessionId.Value));
                await store.WriteArtifactAsync(sessionId, SessionArtifact.Ontology, model, cancellationToken);
                return model;
            },
            model => ("ontology", Counts(
                ("classes", model.Classes.Count),
                ("objectProperties", model.ObjectProperties.Count),
                ("dataProperties", model.DataProperties.Count))));

        await run.StageAsync(
            PipelineStage.Projection,
            async () =>
            {
                var turtle = adapters.Projector.ToTurtle(ontology);
                await store.WriteTextArtifactAsync(sessionId, SessionArtifact.OntologyTurtle, turtle, cancellationToken);
                return turtle;
            },
            turtle => ("turtle", Counts(("characters", turtle.Length))));
    }

    private async Task<(Domain.Schema.SchemaModel Schema, int Tables, int Accepted)> LoadSuggestionsAsync(
        SessionWorkspace workspace,
        IngestedDatabase database,
        SessionSchema current,
        CancellationToken cancellationToken)
    {
        var set = workspace.SampleId is null
            ? null
            : await adapters.Precomputed.FindAsync(workspace.SampleId, LlmDataPolicy.Full, cancellationToken);
        if (set is null)
        {
            return (current.Schema, 0, 0);
        }

        var (updated, accepted) = await LlmSchemaUpdater.ApplyAsync(current, set, database, adapters.ForeignKeyInferrer, cancellationToken);
        await store.WriteArtifactAsync(workspace.Id, SessionArtifact.Schema, updated, cancellationToken);
        await store.WriteArtifactAsync(workspace.Id, SessionArtifact.Suggestions, set, cancellationToken);
        return (updated.Schema, set.Tables.Count, accepted);
    }

    private async Task FailAsync(Run run, string message, CancellationToken cancellationToken)
    {
        await store.SetStatusAsync(run.SessionId, SessionStatus.Failed, cancellationToken);
        run.Publish(PipelineEventKind.StageFailed, run.CurrentStage, message: message);
    }

    private static Dictionary<string, long> Counts(params (string Name, long Value)[] counts) =>
        counts.ToDictionary(count => count.Name, count => count.Value, StringComparer.Ordinal);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pipeline requested for missing session {SessionId}.")]
    private partial void LogSessionMissing(string sessionId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Pipeline stage {Stage} failed for session {SessionId}.")]
    private partial void LogStageFailed(Exception exception, string sessionId, PipelineStage? stage);

    /// <summary>State of one run: the current stage and event publishing.</summary>
    private sealed class Run(SessionId sessionId, ISessionEventFeed events, TimeProvider timeProvider)
    {
        public SessionId SessionId { get; } = sessionId;

        public PipelineStage? CurrentStage { get; private set; }

        public async Task<T> StageAsync<T>(
            PipelineStage stage,
            Func<Task<T>> work,
            Func<T, (string Artifact, Dictionary<string, long> Counts)> summarize)
        {
            CurrentStage = stage;
            Publish(PipelineEventKind.StageStarted, stage);
            var result = await work();
            var (artifact, counts) = summarize(result);
            Publish(PipelineEventKind.StageArtifact, stage, artifact, counts);
            Publish(PipelineEventKind.StageCompleted, stage);
            return result;
        }

        public void Publish(
            PipelineEventKind kind,
            PipelineStage? stage,
            string? artifact = null,
            IReadOnlyDictionary<string, long>? counts = null,
            string? message = null) =>
            events.Publish(
                SessionId,
                new PipelineEvent(0, kind, stage, timeProvider.GetUtcNow(), artifact, counts, message));
    }
}
