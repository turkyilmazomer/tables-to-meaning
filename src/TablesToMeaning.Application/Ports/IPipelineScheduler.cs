using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Ports;

/// <summary>Queues pipeline runs for background execution.</summary>
public interface IPipelineScheduler
{
    /// <summary>Queues a run for a session.</summary>
    /// <param name="sessionId">The session.</param>
    /// <returns><see langword="false"/> when the queue is full.</returns>
    bool TrySchedule(SessionId sessionId);
}
