using Microsoft.Extensions.Logging.Abstractions;
using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Application.Tests.Fakes;
using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Application.Tests;

public sealed class OntologyPipelineTests
{
    private readonly InMemorySessionStore _store = new();
    private readonly RecordingEventFeed _events = new();
    private readonly SessionId _sessionId = SessionId.New();

    [Fact]
    public async Task Runs_every_stage_in_order_and_completes()
    {
        await CreateSessionAsync();

        await CreatePipeline(new StubAdapters()).RunAsync(_sessionId, TestContext.Current.CancellationToken);

        var stages = _events.Events.Where(e => e.Kind == PipelineEventKind.StageStarted).Select(e => e.Stage);
        stages.ShouldBe(Enum.GetValues<PipelineStage>().Cast<PipelineStage?>());
        _events.Events.Select(e => e.Sequence).ShouldBe(Enumerable.Range(1, _events.Events.Count).Select(i => (long)i));
        _events.Events[^1].Kind.ShouldBe(PipelineEventKind.PipelineCompleted);
        (await _store.FindAsync(_sessionId, TestContext.Current.CancellationToken))!.Status.ShouldBe(SessionStatus.Completed);
    }

    [Fact]
    public async Task Each_stage_publishes_started_artifact_completed()
    {
        await CreateSessionAsync();

        await CreatePipeline(new StubAdapters()).RunAsync(_sessionId, TestContext.Current.CancellationToken);

        var schemaEvents = _events.Events.Where(e => e.Stage == PipelineStage.Schema).Select(e => e.Kind);
        schemaEvents.ShouldBe([PipelineEventKind.StageStarted, PipelineEventKind.StageArtifact, PipelineEventKind.StageCompleted]);
        var mapping = _events.Events.Single(e => e is { Stage: PipelineStage.DirectMapping, Kind: PipelineEventKind.StageArtifact });
        var counts = mapping.Counts.ShouldNotBeNull();
        counts["classes"].ShouldBe(2);
        counts["objectProperties"].ShouldBe(1);
    }

    [Fact]
    public async Task Stores_schema_with_inferred_foreign_keys_ontology_and_turtle()
    {
        await CreateSessionAsync();

        await CreatePipeline(new StubAdapters()).RunAsync(_sessionId, TestContext.Current.CancellationToken);

        var schema = (SessionSchema)_store.Artifacts[(_sessionId, SessionArtifact.Schema)];
        schema.Schema.ForeignKeys.ShouldBe([StubAdapters.InferredAlbumArtist]);
        schema.Profiles.Count.ShouldBe(2);
        var ontology = (OntologyModel)_store.Artifacts[(_sessionId, SessionArtifact.Ontology)];
        ontology.BaseIri.ShouldBe("https://example.org/tables-to-meaning/chinook/");
        _store.Artifacts[(_sessionId, SessionArtifact.OntologyTurtle)].ShouldBe("# 2 classes");
    }

    [Fact]
    public async Task Reports_a_rejected_database_with_its_user_safe_message()
    {
        await CreateSessionAsync();
        var adapters = new StubAdapters { IngestFailure = new DatabaseRejectedException("The file is not a SQLite database.") };

        await CreatePipeline(adapters).RunAsync(_sessionId, TestContext.Current.CancellationToken);

        var failure = _events.Events[^1];
        failure.Kind.ShouldBe(PipelineEventKind.StageFailed);
        failure.Stage.ShouldBe(PipelineStage.Ingest);
        failure.Message.ShouldBe("The file is not a SQLite database.");
        (await _store.FindAsync(_sessionId, TestContext.Current.CancellationToken))!.Status.ShouldBe(SessionStatus.Failed);
    }

    [Fact]
    public async Task Hides_unexpected_error_details_from_events()
    {
        await CreateSessionAsync();
        var adapters = new StubAdapters { ProfileFailure = new InvalidOperationException("SQLite error at /secret/path") };

        await CreatePipeline(adapters).RunAsync(_sessionId, TestContext.Current.CancellationToken);

        var failure = _events.Events[^1];
        failure.Stage.ShouldBe(PipelineStage.Profile);
        failure.Message.ShouldNotBeNull().ShouldNotContain("secret");
        _store.Artifacts.ShouldNotContainKey((_sessionId, SessionArtifact.Ontology));
    }

    [Fact]
    public async Task Does_nothing_for_a_missing_session()
    {
        await CreatePipeline(new StubAdapters()).RunAsync(_sessionId, TestContext.Current.CancellationToken);

        _events.Events.ShouldBeEmpty();
    }

    private Task<SessionWorkspace> CreateSessionAsync() =>
        _store.CreateFromSampleAsync(_sessionId, FakeSampleCatalog.Chinook, TestContext.Current.CancellationToken);

    private OntologyPipeline CreatePipeline(StubAdapters adapters) => new(
        adapters.AsAdapters(),
        _store,
        _events,
        new PipelineSettings(PipelineSettings.DefaultBaseIri),
        TimeProvider.System,
        NullLogger<OntologyPipeline>.Instance);
}
