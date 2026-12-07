using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.UseCases;

/// <summary>Reads a session's schema and column profiles.</summary>
public sealed class GetSessionSchema(ISessionStore store)
{
    /// <summary>Reads the schema.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The schema with profiles, or a status explaining why it is unavailable.</returns>
    public Task<SessionQueryResult<SessionSchema>> ExecuteAsync(SessionId sessionId, CancellationToken cancellationToken) =>
        SessionArtifactReader.ReadAsync<SessionSchema>(store, sessionId, SessionArtifact.Schema, cancellationToken);
}
