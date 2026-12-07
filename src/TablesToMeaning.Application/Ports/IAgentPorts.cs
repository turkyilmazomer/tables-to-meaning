using TablesToMeaning.Application.Agent;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Ports;

/// <summary>The bundled samples with their walkthrough ontology, built once and shared read-only by every agent.</summary>
public interface IAgentSampleWorlds
{
    /// <summary>Gets a sample's world, building it the first time.</summary>
    /// <param name="sampleId">The sample.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The world, or null for an unknown sample or when it could not be built.</returns>
    Task<AgentWorld?> GetAsync(string sampleId, CancellationToken cancellationToken);
}

/// <summary>
/// Connection codes that let a user's own agent read their session: random, shown once, stored only as a SHA-256 hash,
/// revocable, and gone with the session.
/// </summary>
public interface IAgentConnectionStore
{
    /// <summary>Creates a code for a session, replacing (revoking) the one it had.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The code (never stored as is).</returns>
    Task<string> CreateAsync(SessionId sessionId, CancellationToken cancellationToken);

    /// <summary>Finds the session of a code.</summary>
    /// <param name="code">The code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The session, or null for an unknown or revoked code.</returns>
    Task<SessionId?> ResolveAsync(string code, CancellationToken cancellationToken);

    /// <summary>Revokes a session's code.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    Task RevokeAsync(SessionId sessionId, CancellationToken cancellationToken);

    /// <summary>Whether a session has a code.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when it has one.</returns>
    Task<bool> HasCodeAsync(SessionId sessionId, CancellationToken cancellationToken);
}
