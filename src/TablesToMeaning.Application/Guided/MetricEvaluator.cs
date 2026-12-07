using System.Globalization;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Metrics;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Application.Guided;

/// <summary>The value of a metric definition on the session database, or why it cannot be computed.</summary>
/// <param name="Value">The value.</param>
/// <param name="Sql">The query that ran (with the derived joins).</param>
/// <param name="Error">A user-safe reason when there is no value.</param>
/// <param name="ErrorCode">A guard refusal as a code and parameters, for the UI.</param>
public sealed record MetricCheck(double? Value, string? Sql, string? Error, Errors.UserError? ErrorCode = null);

/// <summary>What the guided flow needs to compute metrics and start knowledge graph builds.</summary>
/// <param name="Guard">The SQL guard.</param>
/// <param name="GuardSettings">Guard limits.</param>
/// <param name="Scheduler">Knowledge graph build queue.</param>
public sealed record GuidedDataAccess(ISqlGuardedExecutor Guard, SqlGuardSettings GuardSettings, IKnowledgeGraphScheduler Scheduler);

/// <summary>Computes metric definitions through the SQL guard: compose the query, run it read-only, expect one number.</summary>
public static class MetricEvaluator
{
    /// <summary>Key of a definition in the value cache.</summary>
    /// <param name="grain">The grain table.</param>
    /// <param name="expression">The expression.</param>
    /// <returns>The key.</returns>
    public static string Key(string grain, string expression) => $"{grain.Trim()}\u001f{expression.Trim()}";

    /// <summary>Computes a definition.</summary>
    /// <param name="access">Guard and limits.</param>
    /// <param name="databasePath">The session database.</param>
    /// <param name="schema">The schema.</param>
    /// <param name="state">The guided state (roles for the join paths).</param>
    /// <param name="grain">The grain table.</param>
    /// <param name="expression">The aggregate expression.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The value or the reason there is none.</returns>
    public static async Task<MetricCheck> EvaluateAsync(
        GuidedDataAccess access,
        string databasePath,
        SchemaModel schema,
        GuidedSessionState state,
        string grain,
        string expression,
        CancellationToken cancellationToken)
    {
        var (query, error) = MetricQueryBuilder.Build(schema, state, grain, expression);
        if (query is null)
        {
            return new MetricCheck(null, null, error);
        }

        var policy = new GuardPolicy(query.Tables, access.GuardSettings.Timeout, access.GuardSettings.MaxRows);
        var result = await access.Guard.ExecuteAsync(databasePath, query.Sql, policy, cancellationToken);
        if (!result.Succeeded)
        {
            return new MetricCheck(null, query.Sql, GuardMessage(result), result.UserError);
        }

        if (result.Rows.Count != 1)
        {
            return new MetricCheck(null, query.Sql, "The expression must be an aggregate such as SUM(…), AVG(…) or COUNT(*): it returned more than one row.");
        }

        return result.Rows[0][0] switch
        {
            null => new MetricCheck(null, query.Sql, "The expression returns no value on this database."),
            long or double => new MetricCheck(Convert.ToDouble(result.Rows[0][0], CultureInfo.InvariantCulture), query.Sql, null),
            _ => new MetricCheck(null, query.Sql, "The expression must return a number."),
        };
    }

    private static string GuardMessage(GuardedResult result) => result.Error switch
    {
        GuardErrorKind.Timeout => "The expression took too long to compute.",
        GuardErrorKind.NotAllowed => result.Message ?? "The expression uses something that is not allowed.",
        _ => result.Message ?? "The expression is not valid SQL.",
    };
}
