using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Ports;

/// <summary>Per-session pipeline event feed. Late subscribers receive the events published so far, then live events.</summary>
public interface ISessionEventFeed
{
    /// <summary>Publishes an event and assigns its sequence number.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="pipelineEvent">The event (its sequence is ignored).</param>
    /// <returns>The published event with its sequence number.</returns>
    PipelineEvent Publish(SessionId sessionId, PipelineEvent pipelineEvent);

    /// <summary>Streams past and future events until a terminal event or cancellation.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The events in sequence order.</returns>
    IAsyncEnumerable<PipelineEvent> SubscribeAsync(SessionId sessionId, CancellationToken cancellationToken);

    /// <summary>Forgets a session's events (after the session expires).</summary>
    /// <param name="sessionId">The session.</param>
    void Remove(SessionId sessionId);
}
