using System.Collections.Concurrent;
using TablesToMeaning.Application.Errors;

namespace TablesToMeaning.Application.Agent;

/// <summary>What a limited call does.</summary>
public enum AgentAction
{
    /// <summary>Any tool call.</summary>
    Call,

    /// <summary>Opening a context.</summary>
    Open,

    /// <summary>Running a query.</summary>
    Query,

    /// <summary>A build tool: reading a step, making a decision, checking a metric or completing a step.</summary>
    Build,
}

/// <summary>
/// Fixed one-minute windows per key: per MCP session (when the client sends <c>Mcp-Session-Id</c>), per context, and
/// server-wide. Two MCP sessions never share a window, even from the same address: claude.ai connectors all reach the
/// server from a few addresses, so limiting by address would let one user use up everyone's calls.
/// </summary>
public sealed class AgentRateLimiter(AgentSettings settings, TimeProvider time)
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private const int PruneThreshold = 10_000;

    private readonly ConcurrentDictionary<string, Counter> _counters = new(StringComparer.Ordinal);

    /// <summary>Counts a call, or throws when one of its windows is full.</summary>
    /// <param name="action">What the call does.</param>
    /// <param name="caller">Who calls.</param>
    /// <param name="contextId">The context, when the call has one.</param>
    public void Acquire(AgentAction action, AgentCaller caller, string? contextId)
    {
        var checks = new List<(string Key, int Limit, string Scope)>();
        if (caller.McpSessionId is { Length: > 0 } session)
        {
            checks.Add(($"session:{session}:call", settings.CallsPerSessionPerMinute, "MCP session"));
            if (action == AgentAction.Open)
            {
                checks.Add(($"session:{session}:open", settings.OpensPerSessionPerMinute, "MCP session"));
            }

            if (action == AgentAction.Query)
            {
                checks.Add(($"session:{session}:query", settings.QueriesPerSessionPerMinute, "MCP session"));
            }
        }

        if (contextId is not null && action == AgentAction.Build)
        {
            // Building a sample takes dozens of decisions in a row: build calls have their own, larger window per context.
            checks.Add(($"context:{contextId}:build", settings.BuildsPerContextPerMinute, "context"));
        }
        else if (contextId is not null)
        {
            checks.Add(($"context:{contextId}:call", settings.CallsPerContextPerMinute, "context"));
            if (action == AgentAction.Query)
            {
                checks.Add(($"context:{contextId}:query", settings.QueriesPerContextPerMinute, "context"));
            }
        }

        if (action == AgentAction.Open)
        {
            checks.Add(("global:open", settings.GlobalOpensPerMinute, "server"));
        }

        if (action == AgentAction.Query)
        {
            checks.Add(("global:query", settings.GlobalQueriesPerMinute, "server"));
        }

        Take(checks, action);
    }

    private void Take(List<(string Key, int Limit, string Scope)> checks, AgentAction action)
    {
        var now = time.GetUtcNow();
        if (_counters.Count > PruneThreshold)
        {
            foreach (var stale in _counters.Where(pair => now - pair.Value.Start >= Window).Select(pair => pair.Key).ToList())
            {
                _counters.TryRemove(stale, out _);
            }
        }

        // All windows are checked before any is counted, so a refused call costs nothing.
        lock (_counters)
        {
            var counters = checks.Select(check => (Check: check, Counter: _counters.GetOrAdd(check.Key, _ => new Counter(now)))).ToList();
            foreach (var (check, counter) in counters)
            {
                counter.Roll(now);
                if (counter.Count >= check.Limit)
                {
                    throw new AgentToolException(check.Scope == "server"
                        ? UserError.Of("agent.busy")
                        : UserError.Of("agent.rate", ("action", ActionName(action)), ("scope", check.Scope)));
                }
            }

            foreach (var (_, counter) in counters)
            {
                counter.Count++;
            }
        }
    }

    private static string ActionName(AgentAction action) => action switch
    {
        AgentAction.Open => "open",
        AgentAction.Query => "run_query",
        AgentAction.Build => "build",
        _ => "tool",
    };

    private sealed class Counter(DateTimeOffset start)
    {
        public DateTimeOffset Start { get; private set; } = start;

        public int Count { get; set; }

        public void Roll(DateTimeOffset now)
        {
            if (now - Start >= Window)
            {
                Start = now;
                Count = 0;
            }
        }
    }
}
