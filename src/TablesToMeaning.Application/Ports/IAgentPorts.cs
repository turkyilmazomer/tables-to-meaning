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

/// <summary>What a connection code opens.</summary>
/// <param name="SessionId">The session.</param>
/// <param name="CanBuild">The user let the assistant make decisions in steps 1 to 4, not only read and query.</param>
public sealed record AgentConnection(SessionId SessionId, bool CanBuild);

/// <summary>Whether a session has a connection code, and what it allows.</summary>
/// <param name="Active">It has one.</param>
/// <param name="CanBuild">The code lets the assistant make decisions.</param>
public sealed record AgentCodeStatus(bool Active, bool CanBuild);

/// <summary>
/// Connection codes that let a user's own agent read their session (and, when the user allows it, build its ontology):
/// random, shown once, stored only as a SHA-256 hash, revocable, and gone with the session.
/// </summary>
public interface IAgentConnectionStore
{
    /// <summary>Creates a code for a session, replacing (revoking) the one it had.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="canBuild">The assistant may also make decisions in steps 1 to 4.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The code (never stored as is).</returns>
    Task<string> CreateAsync(SessionId sessionId, bool canBuild, CancellationToken cancellationToken);

    /// <summary>Finds the session of a code.</summary>
    /// <param name="code">The code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The session and what the code allows, or null for an unknown or revoked code.</returns>
    Task<AgentConnection?> ResolveAsync(string code, CancellationToken cancellationToken);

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

    /// <summary>Whether a session has a code and what it allows.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The status.</returns>
    Task<AgentCodeStatus> GetStatusAsync(SessionId sessionId, CancellationToken cancellationToken);
}
