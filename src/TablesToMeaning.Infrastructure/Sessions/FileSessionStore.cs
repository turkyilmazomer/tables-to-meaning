using System.Text.Json;
using Microsoft.Extensions.Options;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Samples;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Infrastructure.Serialization;

namespace TablesToMeaning.Infrastructure.Sessions;

/// <summary>
/// Stores each session in its own folder: <c>session.json</c>, a private <c>db.sqlite</c> copy and <c>artifacts/</c>.
/// Folder names are validated <see cref="SessionId"/> values only, so paths cannot escape the root.
/// Sessions older than the time-to-live are treated as missing even before cleanup deletes them.
/// </summary>
internal sealed class FileSessionStore(IOptions<SessionStorageOptions> options, TimeProvider timeProvider) : ISessionStore, IDisposable
{
    private const string MetadataFileName = "session.json";
    private const string DatabaseFileName = "db.sqlite";
    private const string ArtifactsFolderName = "artifacts";

    private readonly string _root = options.Value.ResolveRoot();
    private readonly TimeSpan _timeToLive = options.Value.TimeToLive;
    private readonly SemaphoreSlim _metadataLock = new(1, 1);

    public async Task<SessionWorkspace> CreateFromSampleAsync(SessionId sessionId, SampleInfo sample, CancellationToken cancellationToken)
    {
        var folder = FolderOf(sessionId);
        Directory.CreateDirectory(Path.Combine(folder, ArtifactsFolderName));

        var databasePath = Path.Combine(folder, DatabaseFileName);
        await using (var source = File.OpenRead(sample.DatabasePath))
        await using (var target = File.Create(databasePath))
        {
            await source.CopyToAsync(target, cancellationToken);
        }

        var record = new SessionRecord(sessionId.Value, sample.Id, timeProvider.GetUtcNow(), SessionStatus.Pending);
        await WriteJsonAtomicAsync(Path.Combine(folder, MetadataFileName), record, cancellationToken);
        return ToWorkspace(sessionId, record);
    }

    public async Task<SessionWorkspace> CreateFromUploadAsync(SessionId sessionId, Stream content, CancellationToken cancellationToken)
    {
        var folder = FolderOf(sessionId);
        Directory.CreateDirectory(Path.Combine(folder, ArtifactsFolderName));
        var databasePath = Path.Combine(folder, DatabaseFileName);
        await using (var target = File.Create(databasePath))
        {
            await content.CopyToAsync(target, cancellationToken);
        }

        var record = new SessionRecord(sessionId.Value, null, timeProvider.GetUtcNow(), SessionStatus.Pending);
        await WriteJsonAtomicAsync(Path.Combine(folder, MetadataFileName), record, cancellationToken);
        return ToWorkspace(sessionId, record);
    }

    public Task DeleteAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        var folder = FolderOf(sessionId);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        return Task.CompletedTask;
    }

    public async Task<SessionWorkspace?> FindAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        var record = await ReadRecordAsync(sessionId, cancellationToken);
        return record is null || IsExpired(record) ? null : ToWorkspace(sessionId, record);
    }

    public async Task SetStatusAsync(SessionId sessionId, SessionStatus status, CancellationToken cancellationToken)
    {
        await _metadataLock.WaitAsync(cancellationToken);
        try
        {
            var record = await ReadRecordAsync(sessionId, cancellationToken)
                ?? throw new InvalidOperationException($"Session {sessionId} does not exist.");
            await WriteJsonAtomicAsync(Path.Combine(FolderOf(sessionId), MetadataFileName), record with { Status = status }, cancellationToken);
        }
        finally
        {
            _metadataLock.Release();
        }
    }

    public Task WriteArtifactAsync<T>(SessionId sessionId, SessionArtifact artifact, T value, CancellationToken cancellationToken) =>
        WriteJsonAtomicAsync(ArtifactPath(sessionId, artifact), value, cancellationToken);

    public async Task<T?> ReadArtifactAsync<T>(SessionId sessionId, SessionArtifact artifact, CancellationToken cancellationToken)
        where T : class
    {
        var path = ArtifactPath(sessionId, artifact);
        if (!File.Exists(path))
        {
            return null;
        }

        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonDefaults.Options, cancellationToken);
    }

    public async Task WriteTextArtifactAsync(SessionId sessionId, SessionArtifact artifact, string content, CancellationToken cancellationToken)
    {
        var path = ArtifactPath(sessionId, artifact);
        var temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, content, cancellationToken);
        File.Move(temporary, path, overwrite: true);
    }

    public async Task<string?> ReadTextArtifactAsync(SessionId sessionId, SessionArtifact artifact, CancellationToken cancellationToken)
    {
        var path = ArtifactPath(sessionId, artifact);
        return File.Exists(path) ? await File.ReadAllTextAsync(path, cancellationToken) : null;
    }

    public async Task<IReadOnlyList<SessionId>> DeleteCreatedBeforeAsync(DateTimeOffset cutoff, IReadOnlySet<SessionId> keep, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(_root))
        {
            return [];
        }

        var deleted = new List<SessionId>();
        foreach (var folder in Directory.EnumerateDirectories(_root))
        {
            if (!SessionId.TryParse(Path.GetFileName(folder), out var sessionId) || keep.Contains(sessionId))
            {
                continue;
            }

            var record = await ReadRecordAsync(sessionId, cancellationToken);
            var createdAt = record?.CreatedAt ?? Directory.GetCreationTimeUtc(folder);
            if (createdAt < cutoff)
            {
                Directory.Delete(folder, recursive: true);
                deleted.Add(sessionId);
            }
        }

        return deleted;
    }

    private static readonly Dictionary<SessionArtifact, string> ArtifactFileNames = new()
    {
        [SessionArtifact.Schema] = "schema.json",
        [SessionArtifact.Profiles] = "profiles.json",
        [SessionArtifact.Ontology] = "ontology.json",
        [SessionArtifact.OntologyTurtle] = "ontology.ttl",
        [SessionArtifact.Guided] = "guided.json",
        [SessionArtifact.Suggestions] = "suggestions.json",
        [SessionArtifact.MetricValues] = "metric-values.json",
        [SessionArtifact.KnowledgeGraph] = "knowledge-graph.json",
        [SessionArtifact.Mapping] = "mapping.ttl",
        [SessionArtifact.Shapes] = "shapes.ttl",
        [SessionArtifact.Inferences] = "inferences.json",
        [SessionArtifact.Quality] = "quality.json",
        [SessionArtifact.QualityTurtle] = "quality-report.ttl",
        [SessionArtifact.Instances] = "instances.json",
        [SessionArtifact.Queries] = "queries.json",
        [SessionArtifact.AgentCode] = "agent-code.json",
    };

    public void Dispose() => _metadataLock.Dispose();

    private string FolderOf(SessionId sessionId) => Path.Combine(_root, sessionId.Value);

    /// <summary>The file an artifact of a session is stored in (for copying whole artifacts without reading them).</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="artifact">The artifact.</param>
    /// <returns>The path.</returns>
    internal string ArtifactFile(SessionId sessionId, SessionArtifact artifact) => ArtifactPath(sessionId, artifact);

    private string ArtifactPath(SessionId sessionId, SessionArtifact artifact) =>
        ArtifactFileNames.TryGetValue(artifact, out var fileName)
            ? Path.Combine(FolderOf(sessionId), ArtifactsFolderName, fileName)
            : throw new ArgumentOutOfRangeException(nameof(artifact), artifact, "Unknown artifact.");

    private bool IsExpired(SessionRecord record) => record.CreatedAt + _timeToLive < timeProvider.GetUtcNow();

    private SessionWorkspace ToWorkspace(SessionId sessionId, SessionRecord record) =>
        new(sessionId, record.SampleId, Path.Combine(FolderOf(sessionId), DatabaseFileName), record.CreatedAt, record.Status);

    private async Task<SessionRecord?> ReadRecordAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        var path = Path.Combine(FolderOf(sessionId), MetadataFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<SessionRecord>(stream, JsonDefaults.Options, cancellationToken);
    }

    private static async Task WriteJsonAtomicAsync<T>(string path, T value, CancellationToken cancellationToken)
    {
        var temporary = path + ".tmp";
        await using (var stream = File.Create(temporary))
        {
            await JsonSerializer.SerializeAsync(stream, value, JsonDefaults.Options, cancellationToken);
        }

        File.Move(temporary, path, overwrite: true);
    }

    private sealed record SessionRecord(string Id, string? SampleId, DateTimeOffset CreatedAt, SessionStatus Status);
}
