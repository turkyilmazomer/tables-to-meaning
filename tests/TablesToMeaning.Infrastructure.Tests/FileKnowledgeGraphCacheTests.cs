using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using TablesToMeaning.Application.Samples;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Infrastructure.Sessions;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class FileKnowledgeGraphCacheTests : IDisposable
{
    private const string Key = "chinook-test-key";

    private static readonly SessionArtifact[] Artifacts =
    [
        SessionArtifact.Mapping, SessionArtifact.Shapes, SessionArtifact.Inferences, SessionArtifact.Quality,
        SessionArtifact.QualityTurtle, SessionArtifact.Instances, SessionArtifact.KnowledgeGraph,
    ];

    private static readonly SampleInfo Chinook = new(
        SampleDatabases.Chinook, "Chinook", "Music store", "MIT", "Luis Rocha", RepositoryPaths.SampleDatabase(SampleDatabases.Chinook));

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("op-kg-cache-");
    private readonly FileSessionStore _store;
    private readonly FileKnowledgeGraphCache _cache;

    public FileKnowledgeGraphCacheTests()
    {
        var options = Options.Create(new SessionStorageOptions { Root = _root.FullName });
        _store = new FileSessionStore(options, new FakeTimeProvider());
        _cache = new FileKnowledgeGraphCache(options, _store);
    }

    [Fact]
    public async Task Restores_what_it_stored_and_counts_misses()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var source = await SessionWithArtifactsAsync(cancellationToken);
        var target = SessionId.New();
        await _store.CreateFromSampleAsync(target, Chinook, cancellationToken);

        (await _cache.TryRestoreAsync(Key, target, cancellationToken)).ShouldBeFalse();
        await _cache.StoreAsync(Key, source, cancellationToken);
        (await _cache.TryRestoreAsync(Key, target, cancellationToken)).ShouldBeTrue();

        foreach (var artifact in Artifacts)
        {
            (await _store.ReadTextArtifactAsync(target, artifact, cancellationToken)).ShouldBe(Content(artifact));
        }

        (_cache.Hits, _cache.Misses).ShouldBe((1, 1));
        Directory.EnumerateFiles(Path.GetDirectoryName(_store.ArtifactFile(target, SessionArtifact.KnowledgeGraph))!, "*.tmp").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_reader_polling_during_a_restore_never_meets_a_file_being_written()
    {
        // Found by the load test: restoring with File.Copy over the status file locked it, and a status request at that
        // moment failed with "being used by another process".
        var cancellationToken = TestContext.Current.CancellationToken;
        var source = await SessionWithArtifactsAsync(cancellationToken);
        await _cache.StoreAsync(Key, source, cancellationToken);
        var target = SessionId.New();
        await _store.CreateFromSampleAsync(target, Chinook, cancellationToken);
        await _cache.TryRestoreAsync(Key, target, cancellationToken);

        using var restoring = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var reader = Task.Run(
            async () =>
            {
                var reads = 0;
                while (!restoring.IsCancellationRequested)
                {
                    (await _store.ReadTextArtifactAsync(target, SessionArtifact.KnowledgeGraph, CancellationToken.None)).ShouldBe(Content(SessionArtifact.KnowledgeGraph));
                    reads++;
                }

                return reads;
            },
            cancellationToken);

        for (var attempt = 0; attempt < 40; attempt++)
        {
            (await _cache.TryRestoreAsync(Key, target, cancellationToken)).ShouldBeTrue();
        }

        await restoring.CancelAsync();
        (await reader).ShouldBeGreaterThan(0);
    }

    public void Dispose()
    {
        _cache.Dispose();
        _store.Dispose();
        _root.Delete(recursive: true);
    }

    private static string Content(SessionArtifact artifact) => $"{artifact}:" + new string('x', 1 << 20);

    private async Task<SessionId> SessionWithArtifactsAsync(CancellationToken cancellationToken)
    {
        var source = SessionId.New();
        await _store.CreateFromSampleAsync(source, Chinook, cancellationToken);
        foreach (var artifact in Artifacts)
        {
            await _store.WriteTextArtifactAsync(source, artifact, Content(artifact), cancellationToken);
        }

        return source;
    }
}
