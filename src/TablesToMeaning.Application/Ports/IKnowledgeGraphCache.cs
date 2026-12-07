using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Ports;

/// <summary>
/// Knowledge graphs of bundled samples, kept by sample and decisions so that sessions with the same decisions do not
/// build them again. Only bundled samples are cached: an uploaded database is never shared between sessions.
/// </summary>
public interface IKnowledgeGraphCache
{
    /// <summary>Copies a cached knowledge graph into a session.</summary>
    /// <param name="key">The cache key.</param>
    /// <param name="target">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><see langword="true"/> when the key was cached and the artifacts were copied.</returns>
    Task<bool> TryRestoreAsync(string key, SessionId target, CancellationToken cancellationToken);

    /// <summary>Keeps a session's finished knowledge graph under a key.</summary>
    /// <param name="key">The cache key.</param>
    /// <param name="source">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    Task StoreAsync(string key, SessionId source, CancellationToken cancellationToken);
}
