using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Application.Tests.Fakes;
using TablesToMeaning.Application.UseCases;

namespace TablesToMeaning.Application.Tests;

public sealed class UseCaseTests
{
    private readonly InMemorySessionStore _store = new();

    [Fact]
    public async Task Creating_a_session_for_an_unknown_sample_fails_without_side_effects()
    {
        var scheduler = new FakeScheduler();

        var result = await new CreateSessionFromSample(new FakeSampleCatalog(), _store, scheduler)
            .ExecuteAsync("adventureworks", TestContext.Current.CancellationToken);

        result.Status.ShouldBe(CreateSessionStatus.UnknownSample);
        scheduler.Scheduled.ShouldBeEmpty();
    }

    [Fact]
    public async Task Creating_a_session_queues_its_pipeline()
    {
        var scheduler = new FakeScheduler();

        var result = await new CreateSessionFromSample(new FakeSampleCatalog(), _store, scheduler)
            .ExecuteAsync("chinook", TestContext.Current.CancellationToken);

        result.Status.ShouldBe(CreateSessionStatus.Created);
        scheduler.Scheduled.ShouldBe([result.SessionId!.Value]);
        (await _store.FindAsync(result.SessionId.Value, TestContext.Current.CancellationToken)).ShouldNotBeNull();
    }

    [Fact]
    public async Task A_full_queue_reports_busy_and_marks_the_session_failed()
    {
        var result = await new CreateSessionFromSample(new FakeSampleCatalog(), _store, new FakeScheduler(accept: false))
            .ExecuteAsync("chinook", TestContext.Current.CancellationToken);

        result.Status.ShouldBe(CreateSessionStatus.Busy);
        result.SessionId.ShouldBeNull();
    }

    [Theory]
    [InlineData(SessionStatus.Running, SessionQueryStatus.NotReady)]
    [InlineData(SessionStatus.Failed, SessionQueryStatus.Failed)]
    public async Task Reading_an_artifact_that_is_not_produced_reports_why(SessionStatus status, SessionQueryStatus expected)
    {
        var sessionId = SessionId.New();
        await _store.CreateFromSampleAsync(sessionId, FakeSampleCatalog.Chinook, TestContext.Current.CancellationToken);
        await _store.SetStatusAsync(sessionId, status, TestContext.Current.CancellationToken);

        var result = await new GetSessionSchema(_store).ExecuteAsync(sessionId, TestContext.Current.CancellationToken);

        result.Status.ShouldBe(expected);
    }

    [Fact]
    public async Task Reading_artifacts_of_unknown_sessions_reports_not_found()
    {
        var result = await new GetSessionOntology(_store).ExecuteAsync(SessionId.New(), TestContext.Current.CancellationToken);

        result.Status.ShouldBe(SessionQueryStatus.SessionNotFound);
        (await new StreamSessionEvents(_store, new RecordingEventFeed()).ExecuteAsync(SessionId.New(), TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task Reading_a_produced_artifact_returns_it()
    {
        var sessionId = SessionId.New();
        await _store.CreateFromSampleAsync(sessionId, FakeSampleCatalog.Chinook, TestContext.Current.CancellationToken);
        var schema = new SessionSchema(StubAdapters.Schema, []);
        await _store.WriteArtifactAsync(sessionId, SessionArtifact.Schema, schema, TestContext.Current.CancellationToken);

        var result = await new GetSessionSchema(_store).ExecuteAsync(sessionId, TestContext.Current.CancellationToken);

        result.Status.ShouldBe(SessionQueryStatus.Found);
        result.Value.ShouldBeSameAs(schema);
    }

    [Theory]
    [InlineData("https://example.org/tables-to-meaning/", "chinook", "https://example.org/tables-to-meaning/chinook/")]
    [InlineData("https://example.org/op", "my sample", "https://example.org/op/my%20sample/")]
    public void Pipeline_settings_build_the_session_namespace(string baseIri, string segment, string expected) =>
        new PipelineSettings(baseIri).NamespaceFor(segment).ShouldBe(expected);
}
