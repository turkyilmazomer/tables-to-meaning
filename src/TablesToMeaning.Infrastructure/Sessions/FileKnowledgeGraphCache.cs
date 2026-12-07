using Microsoft.Extensions.Options;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Infrastructure.Sessions;

/// <summary>
/// Knowledge graph cache on disk, next to the sessions (<c>.kg-cache/{key}/</c>): the artifacts are a few megabytes each,
/// too large to keep in memory, so they are copied as files. Sessions get their own copies, so removing an entry never
/// affects a session. At most <see cref="Capacity"/> entries; the oldest is removed first.
/// </summary>
internal sealed class FileKnowledgeGraphCache(IOptions<SessionStorageOptions> options, FileSessionStore store) : IKnowledgeGraphCache, IDisposable
{
    /// <summary>Most cached knowledge graphs.</summary>
    public const int Capacity = 12;

    private const string FolderName = ".kg-cache";

    /// <summary>The artifacts a finished build leaves.</summary>
    private static readonly SessionArtifact[] Artifacts =
    [
        SessionArtifact.Mapping, SessionArtifact.Shapes, SessionArtifact.Inferences, SessionArtifact.Quality,
        SessionArtifact.QualityTurtle, SessionArtifact.Instances, SessionArtifact.KnowledgeGraph,
    ];

    private readonly SemaphoreSlim _lock = new(1, 1);
    private int _hits;
    private int _misses;

    /// <summary>Gets how many restores found their key.</summary>
    public int Hits => _hits;

    /// <summary>Gets how many restores did not.</summary>
    public int Misses => _misses;

    private string Root => Path.Combine(options.Value.ResolveRoot(), FolderName);

    public Task<bool> TryRestoreAsync(string key, SessionId target, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(Root, key);
        if (!Artifacts.All(artifact => File.Exists(Path.Combine(folder, artifact.ToString()))))
        {
            Interlocked.Increment(ref _misses);
            return Task.FromResult(false);
        }

        // The status file goes last: a session shows its knowledge graph only once everything else is in place. Each file is
        // copied next to its place and then moved over it, as the store writes: a reader polling the status meanwhile sees
        // the old file or the new one, never one being written (which it could not open).
        foreach (var artifact in Artifacts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destination = store.ArtifactFile(target, artifact);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            var temporary = $"{destination}.{Guid.NewGuid():N}.tmp";
            File.Copy(Path.Combine(folder, artifact.ToString()), temporary);
            File.Move(temporary, destination, overwrite: true);
        }

        Interlocked.Increment(ref _hits);
        return Task.FromResult(true);
    }

    public async Task StoreAsync(string key, SessionId source, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var folder = Path.Combine(Root, key);
            if (Directory.Exists(folder))
            {
                return;
            }

            var staging = Path.Combine(Root, $"{key}.{Guid.NewGuid():N}.tmp");
            Directory.CreateDirectory(staging);
            foreach (var artifact in Artifacts)
            {
                var file = store.ArtifactFile(source, artifact);
                if (!File.Exists(file))
                {
                    Directory.Delete(staging, recursive: true);
                    return;
                }

                await using var input = File.OpenRead(file);
                await using var output = File.Create(Path.Combine(staging, artifact.ToString()));
                await input.CopyToAsync(output, cancellationToken);
            }

            Directory.Move(staging, folder);
            Evict();
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();

    private void Evict()
    {
        var entries = new DirectoryInfo(Root).EnumerateDirectories().Where(entry => !entry.Name.EndsWith(".tmp", StringComparison.Ordinal)).OrderByDescending(entry => entry.CreationTimeUtc).ToList();
        foreach (var stale in entries.Skip(Capacity))
        {
            stale.Delete(recursive: true);
        }
    }
}
