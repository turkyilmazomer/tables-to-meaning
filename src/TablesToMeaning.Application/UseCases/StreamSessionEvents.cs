using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.UseCases;

/// <summary>Streams a session's pipeline events (past events first, then live ones).</summary>
public sealed class StreamSessionEvents(ISessionStore store, ISessionEventFeed events)
{
    /// <summary>Opens the stream.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The event stream, or <see langword="null"/> when the session does not exist.</returns>
    public async Task<IAsyncEnumerable<PipelineEvent>?> ExecuteAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        var workspace = await store.FindAsync(sessionId, cancellationToken);
        return workspace is null ? null : events.SubscribeAsync(sessionId, cancellationToken);
    }
}
