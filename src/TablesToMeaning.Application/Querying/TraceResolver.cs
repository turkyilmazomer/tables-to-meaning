using System.Collections.Concurrent;
using TablesToMeaning.Domain.Querying;

namespace TablesToMeaning.Application.Querying;

/// <summary>Where a trace shown to the user comes from.</summary>
public enum TraceFreshness
{
    /// <summary>Generated now by a model.</summary>
    Live,

    /// <summary>Precomputed; the ontology elements it relies on are unchanged, and its query ran again on this database.</summary>
    Current,

    /// <summary>Precomputed; only metric definitions changed, so its query was expanded again with them (no model).</summary>
    Recomputed,

    /// <summary>Precomputed with the walkthrough's ontology, which differs from this one in the elements listed.</summary>
    Stale,

    /// <summary>Written by the user's own AI agent through the MCP tools and run now by the server's guard.</summary>
    Agent,
}

/// <summary>Whether a trace answers a ready-made question correctly.</summary>
/// <param name="Correct">The result matches the gold query (or, for a question to refuse, the question was refused).</param>
/// <param name="Reason">Why not.</param>
public sealed record QueryVerdict(bool Correct, string? Reason);

/// <summary>A trace as shown: where it comes from, what changed and whether it is correct.</summary>
/// <param name="Trace">The trace.</param>
/// <param name="Freshness">Where it comes from.</param>
/// <param name="ChangedElements">Elements that differ from the ones the trace was computed with.</param>
/// <param name="Verdict">Correctness for ready-made questions; null otherwise.</param>
public sealed record TraceView(QueryTrace Trace, TraceFreshness Freshness, IReadOnlyList<string> ChangedElements, QueryVerdict? Verdict);

/// <summary>
/// Brings a stored trace to the current ontology without a model: unchanged elements → run its query again; only
/// metric definitions changed → expand its macros again and run; anything else → show it as computed, marked stale.
/// </summary>
public sealed class TraceResolver(QuestionAnsweringService answering)
{
    /// <summary>Resolves a stored trace.</summary>
    /// <param name="stored">The stored trace.</param>
    /// <param name="world">The current ontology and data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The trace to show.</returns>
    public async Task<TraceView> ResolveAsync(QueryTrace stored, QueryWorld world, CancellationToken cancellationToken)
    {
        var changed = Changed(stored, world);
        if (changed.Count == 0)
        {
            return new TraceView(await RerunAsync(stored, world, cancellationToken), TraceFreshness.Current, [], null);
        }

        if (stored.SqlTemplate is { } template && changed.All(id => world.MacroIdOf(id) is not null))
        {
            var (sql, metricIds, rows, problem) = await answering.RunAsync(world, template, cancellationToken);
            if (rows is not null)
            {
                var recomputed = stored with { Sql = sql, MetricIds = metricIds, Result = rows, Attempts = [.. stored.Attempts, new QueryAttempt(template, sql, null)] };
                return new TraceView(recomputed with { Elements = world.Fingerprints(QuestionAnsweringService.ElementIds(world, recomputed)) }, TraceFreshness.Recomputed, changed, null);
            }

            return new TraceView(stored with { Message = problem }, TraceFreshness.Stale, changed, null);
        }

        return new TraceView(stored, TraceFreshness.Stale, changed, null);
    }

    /// <summary>Elements whose definition differs from the one stored in the trace (or that no longer exist).</summary>
    /// <param name="stored">The trace.</param>
    /// <param name="world">The current ontology.</param>
    /// <returns>Element ids.</returns>
    public static IReadOnlyList<string> Changed(QueryTrace stored, QueryWorld world) =>
        [.. stored.Elements.Where(element => world.Fingerprint(element.Id) != element.Hash).Select(element => element.Id)];

    private async Task<QueryTrace> RerunAsync(QueryTrace stored, QueryWorld world, CancellationToken cancellationToken)
    {
        if (stored.Sql is null)
        {
            return stored;
        }

        var (_, _, rows, _) = await answering.RunAsync(world, stored.Sql, cancellationToken);
        return rows is null ? stored : stored with { Result = rows };
    }
}

/// <summary>Gold results of ready-made questions, computed through the SQL guard once per sample and question.</summary>
public sealed class GoldAnswers
{
    private readonly ConcurrentDictionary<(string Sample, string Question), QueryRows?> _cache = new();

    /// <summary>Checks a trace against a question.</summary>
    /// <param name="answering">Runs the gold query.</param>
    /// <param name="world">The data.</param>
    /// <param name="sampleId">The sample (cache key).</param>
    /// <param name="question">The question.</param>
    /// <param name="trace">The trace.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The verdict.</returns>
    public async Task<QueryVerdict> VerdictAsync(QuestionAnsweringService answering, QueryWorld world, string sampleId, SampleQuestion question, QueryTrace trace, CancellationToken cancellationToken)
    {
        if (question.Expect == QuestionExpectation.Refuse)
        {
            return trace.Outcome == QueryOutcome.NotCovered
                ? new QueryVerdict(true, null)
                : new QueryVerdict(false, "The question is outside the ontology and should have been refused.");
        }

        if (trace.Result is null)
        {
            return new QueryVerdict(false, trace.Outcome == QueryOutcome.NotCovered ? "The question was refused." : "No query ran.");
        }

        var key = (sampleId, question.Id);
        if (!_cache.TryGetValue(key, out var gold))
        {
            (_, _, gold, _) = await answering.RunAsync(world with { State = world.State with { Decisions = [] } }, question.GoldSql ?? string.Empty, cancellationToken);
            _cache[key] = gold;
        }

        if (gold is null)
        {
            return new QueryVerdict(false, "The gold query did not run.");
        }

        var comparison = ResultComparer.Compare(gold.ToTable(), trace.Result.ToTable());
        return new QueryVerdict(comparison.Matched, comparison.Reason);
    }
}
