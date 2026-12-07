using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.UseCases;

/// <summary>Outcome of creating a session.</summary>
public enum CreateSessionStatus
{
    /// <summary>The session was created and its pipeline queued.</summary>
    Created,

    /// <summary>No sample with the requested identifier.</summary>
    UnknownSample,

    /// <summary>The pipeline queue is full; try again later.</summary>
    Busy,

    /// <summary>The uploaded database failed a check.</summary>
    Rejected,
}

/// <summary>Result of creating a session.</summary>
/// <param name="Status">Outcome.</param>
/// <param name="SessionId">The new session when <paramref name="Status"/> is <see cref="CreateSessionStatus.Created"/>.</param>
public sealed record CreateSessionResult(CreateSessionStatus Status, SessionId? SessionId);

/// <summary>Creates an isolated session from a bundled sample and queues its pipeline.</summary>
public sealed class CreateSessionFromSample(ISampleCatalog catalog, ISessionStore store, IPipelineScheduler scheduler)
{
    /// <summary>Creates the session.</summary>
    /// <param name="sampleId">The sample identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<CreateSessionResult> ExecuteAsync(string sampleId, CancellationToken cancellationToken)
    {
        var sample = catalog.Find(sampleId);
        if (sample is null)
        {
            return new CreateSessionResult(CreateSessionStatus.UnknownSample, null);
        }

        var sessionId = SessionId.New();
        await store.CreateFromSampleAsync(sessionId, sample, cancellationToken);
        if (!scheduler.TrySchedule(sessionId))
        {
            await store.SetStatusAsync(sessionId, SessionStatus.Failed, cancellationToken);
            return new CreateSessionResult(CreateSessionStatus.Busy, null);
        }

        return new CreateSessionResult(CreateSessionStatus.Created, sessionId);
    }
}
