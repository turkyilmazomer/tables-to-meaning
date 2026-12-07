using System.Globalization;
using Microsoft.Extensions.Logging;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Mapping;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Shapes;

namespace TablesToMeaning.Application.KnowledgeGraph;

/// <summary>The ports a knowledge graph build calls.</summary>
/// <param name="Mapping">R2RML writer.</param>
/// <param name="Shapes">SHACL writer.</param>
/// <param name="Materializer">Applies the mapping.</param>
/// <param name="Reasoner">Rule reasoner.</param>
/// <param name="Validator">SHACL validator.</param>
/// <param name="Guard">SQL guard (enumeration values).</param>
public sealed record KnowledgeGraphAdapters(
    IMappingGenerator Mapping,
    IShapeGenerator Shapes,
    IMaterializer Materializer,
    IReasoner Reasoner,
    IShaclValidator Validator,
    ISqlGuardedExecutor Guard);

/// <summary>
/// Builds a session's knowledge graph once step 3 is completed: R2RML mapping, SHACL shapes, materialization,
/// reasoning and validation. The triple limit covers the ontology, asserted and inferred triples together and is
/// checked three times: an estimate before materializing, a counter while materializing, and before adding each
/// reasoning round. Progress and results are stored as session artifacts; failures are stored, not thrown.
/// </summary>
public sealed partial class KnowledgeGraphService(
    ISessionStore store,
    KnowledgeGraphAdapters adapters,
    PipelineSettings pipelineSettings,
    KnowledgeGraphSettings settings,
    IKnowledgeGraphCache cache,
    ILogger<KnowledgeGraphService> logger)
{
    private const string FailureMessage = "The knowledge graph could not be built. Please try again.";

    /// <summary>Marks a session's build as queued.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the status is stored.</returns>
    public Task MarkQueuedAsync(SessionId sessionId, CancellationToken cancellationToken) =>
        store.WriteArtifactAsync(sessionId, SessionArtifact.KnowledgeGraph, KnowledgeGraphState.NotStarted(settings.MaxTriples) with { Status = KnowledgeGraphStatus.Queued }, cancellationToken);

    /// <summary>Builds the knowledge graph of a session whose step 3 is completed.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the build ends.</returns>
    public async Task BuildAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        var workspace = await store.FindAsync(sessionId, cancellationToken);
        var schema = await store.ReadArtifactAsync<SessionSchema>(sessionId, SessionArtifact.Schema, cancellationToken);
        var state = await store.ReadArtifactAsync<GuidedSessionState>(sessionId, SessionArtifact.Guided, cancellationToken);
        if (workspace is null || schema is null || state?.IsCompleted(GuidedStepKind.DefineRelationships) != true)
        {
            return;
        }

        // Bundled samples only: an uploaded database is never shared between sessions.
        var key = workspace.SampleId is { } sampleId ? KnowledgeGraphCacheKey.For(sampleId, pipelineSettings.NamespaceFor(sampleId), schema, state, settings.MaxTriples) : null;
        if (key is not null && await cache.TryRestoreAsync(key, sessionId, cancellationToken))
        {
            LogRestored(sessionId.Value);
            return;
        }

        var run = new Run(store, sessionId, settings.MaxTriples);
        try
        {
            await run.SaveAsync(KnowledgeGraphStatus.Running, cancellationToken);
            await BuildStagesAsync(run, workspace, schema, state, cancellationToken);
            if (key is not null)
            {
                await cache.StoreAsync(key, sessionId, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogBuildFailed(exception, sessionId.Value);
            run.Message = FailureMessage;
            await run.SaveAsync(KnowledgeGraphStatus.Failed, CancellationToken.None);
        }
    }

    private async Task BuildStagesAsync(Run run, SessionWorkspace workspace, SessionSchema schema, GuidedSessionState state, CancellationToken cancellationToken)
    {
        var sessionId = workspace.Id;
        var members = await EnumerationMemberReader.ReadAsync(adapters.Guard, workspace.DatabasePath, schema.Schema, state, settings.QueryTimeout, cancellationToken);
        var ontology = OntologyBuilder.Build(schema.Schema, state, pipelineSettings.NamespaceFor(workspace.SampleId ?? sessionId.Value), members);

        var mapping = MappingBuilder.Build(schema.Schema, state, ontology);
        await store.WriteTextArtifactAsync(sessionId, SessionArtifact.Mapping, adapters.Mapping.ToTurtle(mapping), cancellationToken);
        await run.StageAsync(KnowledgeGraphStage.Mapping, cancellationToken, ("triplesMaps", mapping.TriplesMaps.Count));

        var shapes = ShapeBuilder.Build(schema.Schema, schema.Profiles, ontology);
        await store.WriteTextArtifactAsync(sessionId, SessionArtifact.Shapes, adapters.Shapes.ToTurtle(shapes), cancellationToken);
        await run.StageAsync(KnowledgeGraphStage.Shapes, cancellationToken, ("shapes", shapes.NodeShapes.Count), ("constraints", shapes.NodeShapes.Sum(shape => shape.Constraints.Count)));

        run.OntologyTriples = adapters.Reasoner.CountOntologyTriples(ontology);
        var estimate = TripleEstimator.Estimate(mapping, schema);
        if (run.OntologyTriples + estimate > settings.MaxTriples)
        {
            run.StopAtLimit(KnowledgeGraphStage.Materialization, string.Create(CultureInfo.InvariantCulture, $"About {estimate:N0} triples would be materialized; the limit is {settings.MaxTriples:N0}. The knowledge graph was not built."));
            await run.SaveAsync(KnowledgeGraphStatus.Completed, cancellationToken);
            return;
        }

        var materialized = await adapters.Materializer.MaterializeAsync(workspace.DatabasePath, mapping, settings.MaxTriples - run.OntologyTriples, cancellationToken);
        run.AssertedTriples = materialized.Triples.Count;
        if (materialized.Truncated)
        {
            run.StopAtLimit(KnowledgeGraphStage.Materialization, string.Create(CultureInfo.InvariantCulture, $"Materialization stopped at the {settings.MaxTriples:N0}-triple limit; some rows are missing."));
        }

        await run.StageAsync(KnowledgeGraphStage.Materialization, cancellationToken, ("triples", materialized.Triples.Count), ("estimate", estimate));

        var reasoning = await adapters.Reasoner.ReasonAsync(ontology, materialized.Triples, settings.MaxTriples - run.OntologyTriples - run.AssertedTriples, cancellationToken);
        run.InferredTriples = reasoning.Inferred.Count;
        if (reasoning.Truncated)
        {
            run.StopAtLimit(KnowledgeGraphStage.Reasoning, string.Create(CultureInfo.InvariantCulture, $"Some inferences are missing ({settings.MaxTriples:N0}-triple limit)."));
        }

        await store.WriteArtifactAsync(sessionId, SessionArtifact.Inferences, reasoning.Inferred, cancellationToken);
        await run.StageAsync(KnowledgeGraphStage.Reasoning, cancellationToken, ("inferred", reasoning.Inferred.Count), ("rounds", reasoning.Rounds));

        var outcome = await adapters.Validator.ValidateAsync(shapes, ontology, materialized.Triples, reasoning.Inferred, cancellationToken);
        var report = QualityReportBuilder.Build(shapes, ontology, outcome.Findings, run.LimitReached);
        await store.WriteArtifactAsync(sessionId, SessionArtifact.Quality, report, cancellationToken);
        await store.WriteTextArtifactAsync(sessionId, SessionArtifact.QualityTurtle, outcome.ReportTurtle, cancellationToken);
        await store.WriteArtifactAsync(sessionId, SessionArtifact.Instances, InstanceIndexBuilder.Build(ontology, materialized.Triples, reasoning.Inferred), cancellationToken);
        await run.StageAsync(KnowledgeGraphStage.Validation, cancellationToken, ("violations", report.Violations), ("warnings", report.Warnings));
        await run.SaveAsync(KnowledgeGraphStatus.Completed, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Knowledge graph for session {SessionId} restored from the cache.")]
    private partial void LogRestored(string sessionId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Knowledge graph build failed for session {SessionId}.")]
    private partial void LogBuildFailed(Exception exception, string sessionId);

    /// <summary>Progress of one build, stored after every stage.</summary>
    private sealed class Run(ISessionStore store, SessionId sessionId, long limit)
    {
        private readonly List<KnowledgeGraphStageResult> _stages = [];
        private KnowledgeGraphStage? _limitStage;

        public long OntologyTriples { get; set; }

        public long AssertedTriples { get; set; }

        public long InferredTriples { get; set; }

        public string? Message { get; set; }

        public bool LimitReached => _limitStage is not null;

        public void StopAtLimit(KnowledgeGraphStage stage, string message)
        {
            _limitStage ??= stage;
            Message = message;
        }

        public Task StageAsync(KnowledgeGraphStage stage, CancellationToken cancellationToken, params (string Name, long Value)[] counts)
        {
            _stages.Add(new KnowledgeGraphStageResult(stage, counts.ToDictionary(count => count.Name, count => count.Value, StringComparer.Ordinal)));
            return SaveAsync(KnowledgeGraphStatus.Running, cancellationToken);
        }

        public Task SaveAsync(KnowledgeGraphStatus status, CancellationToken cancellationToken) =>
            store.WriteArtifactAsync(
                sessionId,
                SessionArtifact.KnowledgeGraph,
                new KnowledgeGraphState(status, [.. _stages], OntologyTriples, AssertedTriples, InferredTriples, limit, LimitReached, _limitStage, Message),
                cancellationToken);
    }
}
