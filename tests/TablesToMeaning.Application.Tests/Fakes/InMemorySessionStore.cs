using System.Collections.Concurrent;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Samples;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Tests.Fakes;

internal sealed class InMemorySessionStore : ISessionStore
{
    private readonly ConcurrentDictionary<SessionId, SessionWorkspace> _workspaces = new();
    private readonly ConcurrentDictionary<(SessionId, SessionArtifact), object> _artifacts = new();

    public IReadOnlyDictionary<(SessionId, SessionArtifact), object> Artifacts => _artifacts;

    public Task<SessionWorkspace> CreateFromSampleAsync(SessionId sessionId, SampleInfo sample, CancellationToken cancellationToken)
    {
        var workspace = new SessionWorkspace(sessionId, sample.Id, $"/sessions/{sessionId}/db.sqlite", DateTimeOffset.UnixEpoch, SessionStatus.Pending);
        _workspaces[sessionId] = workspace;
        return Task.FromResult(workspace);
    }

    public Task<SessionWorkspace> CreateFromUploadAsync(SessionId sessionId, Stream content, CancellationToken cancellationToken)
    {
        var workspace = new SessionWorkspace(sessionId, null, $"/sessions/{sessionId}/db.sqlite", DateTimeOffset.UnixEpoch, SessionStatus.Pending);
        _workspaces[sessionId] = workspace;
        return Task.FromResult(workspace);
    }

    public Task DeleteAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        _workspaces.TryRemove(sessionId, out _);
        return Task.CompletedTask;
    }

    public Task<SessionWorkspace?> FindAsync(SessionId sessionId, CancellationToken cancellationToken) =>
        Task.FromResult(_workspaces.GetValueOrDefault(sessionId));

    public Task SetStatusAsync(SessionId sessionId, SessionStatus status, CancellationToken cancellationToken)
    {
        _workspaces[sessionId] = _workspaces[sessionId] with { Status = status };
        return Task.CompletedTask;
    }

    public Task WriteArtifactAsync<T>(SessionId sessionId, SessionArtifact artifact, T value, CancellationToken cancellationToken)
    {
        _artifacts[(sessionId, artifact)] = value!;
        return Task.CompletedTask;
    }

    public Task<T?> ReadArtifactAsync<T>(SessionId sessionId, SessionArtifact artifact, CancellationToken cancellationToken)
        where T : class =>
        Task.FromResult(_artifacts.GetValueOrDefault((sessionId, artifact)) as T);

    public Task WriteTextArtifactAsync(SessionId sessionId, SessionArtifact artifact, string content, CancellationToken cancellationToken)
    {
        _artifacts[(sessionId, artifact)] = content;
        return Task.CompletedTask;
    }

    public Task<string?> ReadTextArtifactAsync(SessionId sessionId, SessionArtifact artifact, CancellationToken cancellationToken) =>
        Task.FromResult(_artifacts.GetValueOrDefault((sessionId, artifact)) as string);

    public Task<IReadOnlyList<SessionId>> DeleteCreatedBeforeAsync(DateTimeOffset cutoff, IReadOnlySet<SessionId> keep, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SessionId>>([]);
}
