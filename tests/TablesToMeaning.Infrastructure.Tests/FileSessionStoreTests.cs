using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Samples;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Infrastructure.Sessions;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class FileSessionStoreTests : IDisposable
{
    private static readonly SampleInfo Chinook = new(
        SampleDatabases.Chinook, "Chinook", "Music store", "MIT", "Luis Rocha", RepositoryPaths.SampleDatabase(SampleDatabases.Chinook));

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("op-sessions-");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly FileSessionStore _store;

    public FileSessionStoreTests() =>
        _store = new FileSessionStore(Options.Create(new SessionStorageOptions { Root = _root.FullName }), _time);

    [Fact]
    public async Task Creates_an_isolated_workspace_with_a_private_database_copy()
    {
        var sessionId = SessionId.New();

        var workspace = await _store.CreateFromSampleAsync(sessionId, Chinook, TestContext.Current.CancellationToken);

        workspace.Status.ShouldBe(SessionStatus.Pending);
        workspace.SampleId.ShouldBe(SampleDatabases.Chinook);
        workspace.DatabasePath.ShouldStartWith(Path.Combine(_root.FullName, sessionId.Value));
        workspace.DatabasePath.ShouldNotBe(Chinook.DatabasePath);
        new FileInfo(workspace.DatabasePath).Length.ShouldBe(new FileInfo(Chinook.DatabasePath).Length);
    }

    [Fact]
    public async Task Round_trips_status_and_artifacts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var sessionId = SessionId.New();
        await _store.CreateFromSampleAsync(sessionId, Chinook, cancellationToken);
        var schema = new SessionSchema(
            new SchemaModel([new TableInfo("Artist", [new ColumnInfo("ArtistId", "INTEGER", false, 1, true)], 275)], []),
            [new TableProfile("Artist", 275, [new ColumnProfile("ArtistId", 0, 275, "1", "275", ["1"], ValuePattern.NumericId)])]);

        await _store.SetStatusAsync(sessionId, SessionStatus.Completed, cancellationToken);
        await _store.WriteArtifactAsync(sessionId, SessionArtifact.Schema, schema, cancellationToken);
        await _store.WriteTextArtifactAsync(sessionId, SessionArtifact.OntologyTurtle, "@prefix : <x:> .", cancellationToken);

        (await _store.FindAsync(sessionId, cancellationToken)).ShouldNotBeNull().Status.ShouldBe(SessionStatus.Completed);
        var read = (await _store.ReadArtifactAsync<SessionSchema>(sessionId, SessionArtifact.Schema, cancellationToken)).ShouldNotBeNull();
        read.Schema.Tables.Single().Columns.Single().IsPrimaryKey.ShouldBeTrue();
        read.Profiles.Single().Columns.Single().Pattern.ShouldBe(ValuePattern.NumericId);
        (await _store.ReadArtifactAsync<SessionSchema>(sessionId, SessionArtifact.Ontology, cancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task Treats_sessions_older_than_the_time_to_live_as_missing()
    {
        var sessionId = SessionId.New();
        await _store.CreateFromSampleAsync(sessionId, Chinook, TestContext.Current.CancellationToken);

        _time.Advance(TimeSpan.FromHours(24) + TimeSpan.FromSeconds(1));

        (await _store.FindAsync(sessionId, TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task Deletes_only_sessions_created_before_the_cutoff_and_ignores_other_folders()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var old = SessionId.New();
        await _store.CreateFromSampleAsync(old, Chinook, cancellationToken);
        _time.Advance(TimeSpan.FromHours(2));
        var kept = SessionId.New();
        await _store.CreateFromSampleAsync(kept, Chinook, cancellationToken);
        _time.Advance(TimeSpan.FromHours(2));
        var recent = SessionId.New();
        await _store.CreateFromSampleAsync(recent, Chinook, cancellationToken);
        Directory.CreateDirectory(Path.Combine(_root.FullName, "not-a-session"));

        var deleted = await _store.DeleteCreatedBeforeAsync(_time.GetUtcNow() - TimeSpan.FromHours(1), new HashSet<SessionId> { kept }, cancellationToken);

        deleted.ShouldBe([old]);
        Directory.Exists(Path.Combine(_root.FullName, kept.Value)).ShouldBeTrue("a session an account keeps is never cleaned up");
        Directory.Exists(Path.Combine(_root.FullName, old.Value)).ShouldBeFalse();
        Directory.Exists(Path.Combine(_root.FullName, recent.Value)).ShouldBeTrue();
        Directory.Exists(Path.Combine(_root.FullName, "not-a-session")).ShouldBeTrue();
    }

    [Fact]
    public async Task Cleanup_service_deletes_expired_sessions_and_forgets_their_events()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var sessionId = SessionId.New();
        await _store.CreateFromSampleAsync(sessionId, Chinook, cancellationToken);
        var events = new InMemorySessionEventFeed();
        events.Publish(sessionId, new PipelineEvent(0, PipelineEventKind.StageStarted, PipelineStage.Ingest, _time.GetUtcNow()));
        var options = Options.Create(new SessionStorageOptions { Root = _root.FullName });
        var cleanup = new SessionCleanupService(
            _store,
            new TablesToMeaning.Infrastructure.Accounts.SqliteAccountStore(new TablesToMeaning.Infrastructure.Accounts.DataPaths(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), options), _time),
            events,
            Options.Create(new SessionStorageOptions { Root = _root.FullName }),
            _time,
            NullLogger<SessionCleanupService>.Instance);

        (await cleanup.CleanupOnceAsync(cancellationToken)).ShouldBe(0);
        _time.Advance(TimeSpan.FromHours(25));
        (await cleanup.CleanupOnceAsync(cancellationToken)).ShouldBe(1);

        Directory.Exists(Path.Combine(_root.FullName, sessionId.Value)).ShouldBeFalse();
        var afterCleanup = events.Publish(sessionId, new PipelineEvent(0, PipelineEventKind.StageStarted, PipelineStage.Ingest, _time.GetUtcNow()));
        afterCleanup.Sequence.ShouldBe(1, "the session's event history must have been forgotten");
    }

    public void Dispose()
    {
        _store.Dispose();
        _root.Delete(recursive: true);
    }
}
