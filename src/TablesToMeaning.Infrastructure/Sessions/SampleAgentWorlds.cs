using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using TablesToMeaning.Application.Agent;
using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Querying;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Infrastructure.Sessions;

/// <summary>
/// The samples with their walkthrough ontology for agents: built once from a hidden session (the knowledge graph warm-up
/// hands over its session; otherwise the first <c>open_sample</c> builds one), then kept in memory and pointed at the
/// sample's own database, which the guard opens read-only. Shared by every agent; nothing in it changes.
/// </summary>
internal sealed class SampleAgentWorlds(IServiceScopeFactory scopes, ISampleCatalog catalog) : IAgentSampleWorlds
{
    private readonly ConcurrentDictionary<string, AgentWorld> _worlds = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _building = new(StringComparer.Ordinal);

    public async Task<AgentWorld?> GetAsync(string sampleId, CancellationToken cancellationToken)
    {
        if (_worlds.TryGetValue(sampleId, out var world))
        {
            return world;
        }

        if (catalog.Find(sampleId) is null)
        {
            return null;
        }

        var gate = _building.GetOrAdd(sampleId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (_worlds.TryGetValue(sampleId, out world))
            {
                return world;
            }

            await using var scope = scopes.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var (sessionId, ready) = await HiddenSampleSession.CreateAsync(services, sampleId, cancellationToken);
            if (sessionId is not { } id)
            {
                return null;
            }

            try
            {
                return ready ? await CaptureAsync(services, sampleId, id, cancellationToken) : null;
            }
            finally
            {
                await services.GetRequiredService<ISessionStore>().DeleteAsync(id, CancellationToken.None);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Keeps the world of a hidden session that has completed the walkthrough (the warm-up's session).</summary>
    /// <param name="services">A scope's services.</param>
    /// <param name="sampleId">The sample.</param>
    /// <param name="sessionId">The hidden session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The world, or null when the session is not ready for questions.</returns>
    public async Task<AgentWorld?> CaptureAsync(IServiceProvider services, string sampleId, SessionId sessionId, CancellationToken cancellationToken)
    {
        var sample = catalog.Find(sampleId);
        var (outcome, session) = await services.GetRequiredService<QuerySessions>().LoadAsync(sessionId, cancellationToken);
        if (sample is null || outcome != GuidedOutcome.Ok || session is null)
        {
            return null;
        }

        // The session's copy is deleted with it; the sample's own database has the same content.
        var world = new AgentWorld(session.World with { DatabasePath = sample.DatabasePath }, session.Schema.Profiles, sample.Title, sample.Description);
        _worlds[sampleId] = world;
        return world;
    }
}
