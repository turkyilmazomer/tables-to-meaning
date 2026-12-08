using System.Collections.Concurrent;
using System.Security.Cryptography;
using TablesToMeaning.Application.Errors;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Agent;

/// <summary>
/// The open contexts, in memory: each has an opaque random id the agent passes back, and sample contexts a separate
/// random id for the read-only watch page. Contexts expire after <see cref="AgentSettings.ContextLifetime"/>; a restart
/// forgets them (the agent is told to open a new one).
/// </summary>
public sealed class AgentContexts(AgentSettings settings, TimeProvider time)
{
    private const int IdBytes = 16;

    private readonly ConcurrentDictionary<string, AgentContext> _byId = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, AgentContext> _byWatch = new(StringComparer.Ordinal);

    /// <summary>Gets the number of open contexts.</summary>
    public int Count
    {
        get
        {
            Prune();
            return _byId.Count;
        }
    }

    /// <summary>Opens a context.</summary>
    /// <param name="kind">Sample or session.</param>
    /// <param name="sampleId">The sample, for sample contexts.</param>
    /// <param name="sessionId">The session, for session contexts.</param>
    /// <param name="canBuild">The code lets the assistant make decisions.</param>
    /// <returns>The context.</returns>
    public AgentContext Open(AgentContextKind kind, string? sampleId, SessionId? sessionId, bool canBuild = false)
    {
        Prune();
        if (_byId.Count >= settings.MaxContexts)
        {
            throw new AgentToolException(UserError.Of("agent.busy"));
        }

        var context = new AgentContext(NewId("ctx_"), kind == AgentContextKind.Sample ? NewId(string.Empty) : null, kind, sampleId, sessionId, time.GetUtcNow(), canBuild);
        _byId[context.Id] = context;
        if (context.WatchId is { } watchId)
        {
            _byWatch[watchId] = context;
        }

        return context;
    }

    /// <summary>Finds an open context.</summary>
    /// <param name="contextId">The id the agent passed.</param>
    /// <returns>The context.</returns>
    public AgentContext Get(string? contextId)
    {
        if (contextId is not null && _byId.TryGetValue(contextId, out var context) && !Expired(context))
        {
            return context.Revoked ? throw new AgentToolException(UserError.Of("agent.codeInvalid")) : context;
        }

        throw new AgentToolException(UserError.Of("agent.contextExpired"));
    }

    /// <summary>Finds a sample context by its watch id.</summary>
    /// <param name="watchId">The watch id.</param>
    /// <returns>The context, or null.</returns>
    public AgentContext? FindByWatch(string watchId) =>
        _byWatch.TryGetValue(watchId, out var context) && !Expired(context) ? context : null;

    /// <summary>Closes every context of a session (its code was revoked): later calls are told the code is no longer valid.</summary>
    /// <param name="sessionId">The session.</param>
    public void CloseSession(SessionId sessionId)
    {
        foreach (var context in _byId.Values.Where(context => context.SessionId == sessionId))
        {
            context.Revoked = true;
        }
    }

    private static string NewId(string prefix) =>
        prefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(IdBytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private bool Expired(AgentContext context) => time.GetUtcNow() - context.OpenedAt >= settings.ContextLifetime;

    private void Prune()
    {
        foreach (var context in _byId.Values.Where(Expired).ToList())
        {
            Remove(context);
        }
    }

    private void Remove(AgentContext context)
    {
        _byId.TryRemove(context.Id, out _);
        if (context.WatchId is { } watchId)
        {
            _byWatch.TryRemove(watchId, out _);
        }
    }
}
