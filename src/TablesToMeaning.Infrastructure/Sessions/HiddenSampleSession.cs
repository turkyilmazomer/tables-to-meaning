using Microsoft.Extensions.DependencyInjection;
using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Application.UseCases;

namespace TablesToMeaning.Infrastructure.Sessions;

/// <summary>
/// A session the server opens for itself on a sample and walks through with Auto mode (the walkthrough's answers in
/// Explore), exactly as a user who follows the walkthrough would: the knowledge graph warm-up and the agents' sample
/// worlds both start from one. The caller deletes it.
/// </summary>
internal static class HiddenSampleSession
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(3);

    /// <summary>Creates the session, waits for the pipeline, applies Auto mode and waits for the knowledge graph.</summary>
    /// <param name="services">A scope's services.</param>
    /// <param name="sampleId">The sample.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The session (the caller deletes it), and whether every step finished in time.</returns>
    public static async Task<(SessionId? SessionId, bool Ready)> CreateAsync(IServiceProvider services, string sampleId, CancellationToken cancellationToken)
    {
        var store = services.GetRequiredService<ISessionStore>();
        var created = await services.GetRequiredService<CreateSessionFromSample>().ExecuteAsync(sampleId, cancellationToken);
        if (created.SessionId is not { } sessionId)
        {
            return (null, false);
        }

        if (!await WaitAsync(() => PipelineDoneAsync(store, sessionId, cancellationToken), cancellationToken))
        {
            return (sessionId, false);
        }

        await services.GetRequiredService<GuidedSessionService>().AutoAsync(sessionId, cancellationToken);
        var ready = await WaitAsync(() => KnowledgeGraphDoneAsync(store, sessionId, cancellationToken), cancellationToken);
        return (sessionId, ready);
    }

    private static async Task<bool> PipelineDoneAsync(ISessionStore store, SessionId sessionId, CancellationToken cancellationToken) =>
        (await store.FindAsync(sessionId, cancellationToken))?.Status is SessionStatus.Completed or SessionStatus.Failed;

    private static async Task<bool> KnowledgeGraphDoneAsync(ISessionStore store, SessionId sessionId, CancellationToken cancellationToken) =>
        (await store.ReadArtifactAsync<KnowledgeGraphState>(sessionId, SessionArtifact.KnowledgeGraph, cancellationToken))?.Status is KnowledgeGraphStatus.Completed or KnowledgeGraphStatus.Failed;

    private static async Task<bool> WaitAsync(Func<Task<bool>> done, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow + MaxWait;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await done())
            {
                return true;
            }

            await Task.Delay(PollInterval, cancellationToken);
        }

        return false;
    }
}
