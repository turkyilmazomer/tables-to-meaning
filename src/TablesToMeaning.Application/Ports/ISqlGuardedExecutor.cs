namespace TablesToMeaning.Application.Ports;

/// <summary>What a guarded query may do.</summary>
/// <param name="AllowedTables">The only tables it may read.</param>
/// <param name="Timeout">How long it may run.</param>
/// <param name="MaxRows">Rows returned at most (more are cut off and reported as truncated).</param>
public sealed record GuardPolicy(IReadOnlyCollection<string> AllowedTables, TimeSpan Timeout, int MaxRows);

/// <summary>Why the guard refused or stopped a query.</summary>
public enum GuardErrorKind
{
    /// <summary>More than one statement.</summary>
    MultipleStatements,

    /// <summary>The query tried something the authorizer does not allow (writes, PRAGMA, ATTACH, other tables, functions).</summary>
    NotAllowed,

    /// <summary>The query ran longer than the policy allows.</summary>
    Timeout,

    /// <summary>The query is not valid SQL.</summary>
    Invalid,
}

/// <summary>One authorizer decision (for traces and error messages).</summary>
/// <param name="Action">The SQLite action, for example <c>READ</c>, <c>FUNCTION</c>, <c>PRAGMA</c>.</param>
/// <param name="Target">Table and column, or function name.</param>
/// <param name="Allowed">Whether it was allowed.</param>
public sealed record GuardDecision(string Action, string? Target, bool Allowed);

/// <summary>Result of a guarded query.</summary>
/// <param name="Columns">Column names.</param>
/// <param name="Rows">Rows (values are <see cref="long"/>, <see cref="double"/>, <see cref="string"/>, byte arrays or null).</param>
/// <param name="Truncated">More rows existed than the policy allows.</param>
/// <param name="Error">Why the query was refused or stopped; null on success.</param>
/// <param name="Message">A user-safe message for the error.</param>
/// <param name="Decisions">Authorizer decisions that were denied.</param>
/// <param name="UserError">The error as a code and parameters, for the UI (the message stays English for the model).</param>
public sealed record GuardedResult(
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    bool Truncated,
    GuardErrorKind? Error,
    string? Message,
    IReadOnlyList<GuardDecision> Decisions,
    Errors.UserError? UserError = null)
{
    /// <summary>Gets a value indicating whether the query ran.</summary>
    public bool Succeeded => Error is null;
}

/// <summary>A streamed row with its column names (shared by all rows of a query).</summary>
/// <param name="Columns">Column names.</param>
/// <param name="Values">Values in column order.</param>
public sealed record GuardedRow(IReadOnlyList<string> Columns, IReadOnlyList<object?> Values);

/// <summary>Thrown by <see cref="ISqlGuardedExecutor.StreamAsync"/> when the guard refuses or stops a query.</summary>
public sealed class GuardRejectedException : Exception
{
    /// <summary>Gets the error as a code and parameters, for the UI.</summary>
    public Errors.UserError? Error { get; init; }

    /// <summary>Initializes a new instance of the <see cref="GuardRejectedException"/> class.</summary>
    public GuardRejectedException()
        : this(GuardErrorKind.Invalid, "The query was refused.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="GuardRejectedException"/> class.</summary>
    /// <param name="message">A user-safe message.</param>
    public GuardRejectedException(string message)
        : this(GuardErrorKind.Invalid, message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="GuardRejectedException"/> class.</summary>
    /// <param name="message">A user-safe message.</param>
    /// <param name="innerException">The cause.</param>
    public GuardRejectedException(string message, Exception innerException)
        : base(message, innerException)
    {
        Kind = GuardErrorKind.Invalid;
        Denied = [];
    }

    /// <summary>Initializes a new instance of the <see cref="GuardRejectedException"/> class.</summary>
    /// <param name="kind">Why.</param>
    /// <param name="message">A user-safe message.</param>
    public GuardRejectedException(GuardErrorKind kind, string message)
        : this(kind, message, [])
    {
    }

    /// <summary>Initializes a new instance of the <see cref="GuardRejectedException"/> class.</summary>
    /// <param name="kind">Why.</param>
    /// <param name="message">A user-safe message.</param>
    /// <param name="denied">Authorizer decisions that were denied.</param>
    public GuardRejectedException(GuardErrorKind kind, string message, IReadOnlyList<GuardDecision> denied)
        : base(message)
    {
        Kind = kind;
        Denied = denied;
    }

    /// <summary>Gets why the query was refused.</summary>
    public GuardErrorKind Kind { get; }

    /// <summary>Gets the authorizer decisions that were denied.</summary>
    public IReadOnlyList<GuardDecision> Denied { get; }
}

/// <summary>
/// Runs read-only SQL on a session database under a guard: a separate read-only connection, exactly one statement,
/// an authorizer that allows only SELECT, reads of the allowed tables and a fixed set of functions, a timeout and a row
/// limit. SQL is never parsed to decide what is safe; SQLite's authorizer decides.
/// </summary>
public interface ISqlGuardedExecutor
{
    /// <summary>Runs a query and returns at most <see cref="GuardPolicy.MaxRows"/> rows.</summary>
    /// <param name="databasePath">The session database.</param>
    /// <param name="sql">One SELECT statement.</param>
    /// <param name="policy">What it may do.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The result or why it was refused.</returns>
    Task<GuardedResult> ExecuteAsync(string databasePath, string sql, GuardPolicy policy, CancellationToken cancellationToken);

    /// <summary>Streams every row of a query (the row limit does not apply; the caller stops reading when it has enough).</summary>
    /// <param name="databasePath">The session database.</param>
    /// <param name="sql">One SELECT statement.</param>
    /// <param name="policy">What it may do.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Rows; throws <see cref="GuardRejectedException"/> when the guard refuses or stops the query.</returns>
    IAsyncEnumerable<GuardedRow> StreamAsync(string databasePath, string sql, GuardPolicy policy, CancellationToken cancellationToken);
}
