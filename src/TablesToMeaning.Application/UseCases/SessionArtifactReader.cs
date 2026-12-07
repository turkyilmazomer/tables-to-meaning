using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.UseCases;

/// <summary>Shared logic for reading a session artifact with a status-aware result.</summary>
internal static class SessionArtifactReader
{
    public static async Task<SessionQueryResult<T>> ReadAsync<T>(
        ISessionStore store,
        SessionId sessionId,
        SessionArtifact artifact,
        CancellationToken cancellationToken)
        where T : class
    {
        var workspace = await store.FindAsync(sessionId, cancellationToken);
        if (workspace is null)
        {
            return new SessionQueryResult<T>(SessionQueryStatus.SessionNotFound, null);
        }

        var value = await store.ReadArtifactAsync<T>(sessionId, artifact, cancellationToken);
        if (value is not null)
        {
            return new SessionQueryResult<T>(SessionQueryStatus.Found, value);
        }

        var status = workspace.Status == SessionStatus.Failed ? SessionQueryStatus.Failed : SessionQueryStatus.NotReady;
        return new SessionQueryResult<T>(status, null);
    }
}
