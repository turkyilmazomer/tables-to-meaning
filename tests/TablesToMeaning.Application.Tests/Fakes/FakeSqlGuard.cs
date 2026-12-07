using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Tests.Fakes;

/// <summary>Answers guarded queries from a script (by default one row with the value 1) and records them.</summary>
internal sealed class FakeSqlGuard : ISqlGuardedExecutor
{
    private readonly ConcurrentQueue<string> _queries = new();

    public Func<string, GuardedResult> Answer { get; init; } = _ => Value(1);

    public IReadOnlyList<string> Queries => [.. _queries];

    public static GuardedResult Value(object? value) => new(["value"], [[value]], false, null, null, []);

    public static GuardedResult Rows(params object?[][] rows) => new(["key", "label"], [.. rows.Select(row => (IReadOnlyList<object?>)row)], false, null, null, []);

    public static GuardedResult Refused(GuardErrorKind kind, string message) => new([], [], false, kind, message, []);

    public Task<GuardedResult> ExecuteAsync(string databasePath, string sql, GuardPolicy policy, CancellationToken cancellationToken)
    {
        _queries.Enqueue(sql);
        return Task.FromResult(Answer(sql));
    }

    public async IAsyncEnumerable<GuardedRow> StreamAsync(string databasePath, string sql, GuardPolicy policy, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var result = await ExecuteAsync(databasePath, sql, policy, cancellationToken);
        foreach (var row in result.Rows)
        {
            yield return new GuardedRow(result.Columns, row);
        }
    }
}

/// <summary>Records scheduled knowledge graph builds.</summary>
internal sealed class FakeKnowledgeGraphScheduler : IKnowledgeGraphScheduler
{
    private readonly ConcurrentQueue<SessionId> _scheduled = new();

    public IReadOnlyList<SessionId> Scheduled => [.. _scheduled];

    public bool TrySchedule(SessionId sessionId)
    {
        _scheduled.Enqueue(sessionId);
        return true;
    }

    public static GuidedDataAccess Access(FakeSqlGuard? guard = null, FakeKnowledgeGraphScheduler? scheduler = null) =>
        new(guard ?? new FakeSqlGuard(), SqlGuardSettings.Default, scheduler ?? new FakeKnowledgeGraphScheduler());
}
