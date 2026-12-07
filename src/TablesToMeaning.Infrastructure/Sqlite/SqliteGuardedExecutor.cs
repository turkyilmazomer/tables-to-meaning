using System.Collections.Frozen;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using TablesToMeaning.Application.Errors;
using TablesToMeaning.Application.Ports;
using SQLitePCL;

namespace TablesToMeaning.Infrastructure.Sqlite;

/// <summary>
/// The SQL guard. Each query gets its own read-only, immutable connection. The statement is prepared with
/// <c>sqlite3_prepare_v2</c> and refused unless nothing but whitespace or comments follows it (Microsoft.Data.Sqlite would
/// otherwise run every statement in the text). While it is prepared, SQLite's authorizer allows only SELECT, reads of
/// the allowed tables, recursive common table expressions and a fixed list of functions; everything else (writes,
/// PRAGMA, ATTACH, other tables, other functions) is denied. A progress handler stops it at the timeout, and the
/// connection's page cache is kept small with temporary data on disk, so a runaway recursion cannot grow memory before
/// the timeout stops it.
/// </summary>
internal sealed partial class SqliteGuardedExecutor : ISqlGuardedExecutor
{
    private const int ProgressInstructions = 1000;

    /// <summary>
    /// Page cache limit (negative: KiB) and temporary storage for guarded connections. Set by the guard itself before the
    /// authorizer is installed; the query cannot change them (PRAGMA is denied).
    /// </summary>
    private const string ConnectionLimits = "PRAGMA cache_size = -8192; PRAGMA temp_store = FILE;";

    /// <summary>Functions a guarded query may call.</summary>
    internal static readonly FrozenSet<string> AllowedFunctions = new[]
    {
        "count", "sum", "total", "avg", "min", "max", "round", "abs", "coalesce", "ifnull", "nullif",
        "strftime", "date", "datetime", "julianday", "lower", "upper", "length", "substr", "trim", "cast",
        "like", "instr", "replace", "iif",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<int, string> ActionNames = new()
    {
        [raw.SQLITE_SELECT] = "SELECT",
        [raw.SQLITE_READ] = "READ",
        [raw.SQLITE_FUNCTION] = "FUNCTION",
        [raw.SQLITE_PRAGMA] = "PRAGMA",
        [raw.SQLITE_ATTACH] = "ATTACH",
        [raw.SQLITE_INSERT] = "INSERT",
        [raw.SQLITE_UPDATE] = "UPDATE",
        [raw.SQLITE_DELETE] = "DELETE",
        [raw.SQLITE_RECURSIVE] = "RECURSIVE",
    };

    public async Task<GuardedResult> ExecuteAsync(string databasePath, string sql, GuardPolicy policy, CancellationToken cancellationToken)
    {
        var rows = new List<IReadOnlyList<object?>>();
        var truncated = false;
        try
        {
            await using var query = await OpenAsync(databasePath, sql, policy, cancellationToken);
            while (query.Next() is { } row)
            {
                if (rows.Count == policy.MaxRows)
                {
                    truncated = true;
                    break;
                }

                rows.Add(row);
            }

            return new GuardedResult(query.Columns, rows, truncated, null, null, []);
        }
        catch (GuardRejectedException exception)
        {
            return new GuardedResult([], [], false, exception.Kind, exception.Message, exception.Denied, exception.Error);
        }
    }

    public async IAsyncEnumerable<GuardedRow> StreamAsync(string databasePath, string sql, GuardPolicy policy, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var query = await OpenAsync(databasePath, sql, policy, cancellationToken);
        while (query.Next() is { } row)
        {
            yield return new GuardedRow(query.Columns, row);
        }
    }

    private static async Task<GuardedQuery> OpenAsync(string databasePath, string sql, GuardPolicy policy, CancellationToken cancellationToken)
    {
        var connection = await SqliteDatabase.OpenReadOnlyAsync(databasePath, cancellationToken);
        try
        {
            return GuardedQuery.Prepare(connection, sql, policy, cancellationToken);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Removes comments and whitespace; what is left after the first statement must be empty.</summary>
    private static bool IsOnlyComments(string tail) => CommentRegex().Replace(tail, string.Empty).Trim().Length == 0;

    [GeneratedRegex(@"--[^\n]*(\n|$)|/\*.*?\*/", RegexOptions.Singleline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex CommentRegex();

    /// <summary>One authorizer callback: the action, its two arguments and the database it concerns (null for a CTE).</summary>
    private sealed record AuthorizerRequest(int Action, string? First, string? Second, string? Database);

    /// <summary>A prepared, authorized statement on its own connection.</summary>
    private sealed class GuardedQuery : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly sqlite3_stmt _statement;
        private readonly Stopwatch _clock;
        private readonly GuardPolicy _policy;
        private readonly CancellationToken _cancellationToken;

        private GuardedQuery(SqliteConnection connection, sqlite3_stmt statement, Stopwatch clock, GuardPolicy policy, CancellationToken cancellationToken)
        {
            _connection = connection;
            _statement = statement;
            _clock = clock;
            _policy = policy;
            _cancellationToken = cancellationToken;
            Columns = [.. Enumerable.Range(0, raw.sqlite3_column_count(statement)).Select(index => raw.sqlite3_column_name(statement, index).utf8_to_string())];
        }

        public IReadOnlyList<string> Columns { get; }

        public static GuardedQuery Prepare(SqliteConnection connection, string sql, GuardPolicy policy, CancellationToken cancellationToken)
        {
            var handle = connection.Handle!;
            if (raw.sqlite3_exec(handle, ConnectionLimits) != raw.SQLITE_OK)
            {
                throw new InvalidOperationException("Could not limit the guarded connection: " + raw.sqlite3_errmsg(handle).utf8_to_string());
            }

            var allowedTables = policy.AllowedTables.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var denied = new List<GuardDecision>();
            raw.sqlite3_set_authorizer(handle, (_, action, first, second, database, _) => Authorize(new AuthorizerRequest(action, first.utf8_to_string(), second.utf8_to_string(), database.utf8_to_string()), allowedTables, denied), null);
            var clock = Stopwatch.StartNew();
            raw.sqlite3_progress_handler(handle, ProgressInstructions, _ => clock.Elapsed > policy.Timeout || cancellationToken.IsCancellationRequested ? 1 : 0, null);

            var code = raw.sqlite3_prepare_v2(handle, sql, out var statement, out var tail);
            try
            {
                Check(handle, code, statement, tail, denied);
            }
            catch
            {
                statement?.Dispose();
                throw;
            }

            return new GuardedQuery(connection, statement, clock, policy, cancellationToken);
        }

        /// <summary>Refuses a statement the authorizer denied, that is not valid, or that is followed by another statement.</summary>
        private static void Check(sqlite3 handle, int code, sqlite3_stmt? statement, string? tail, List<GuardDecision> denied)
        {
            if (code == raw.SQLITE_AUTH || denied.Count > 0)
            {
                throw new GuardRejectedException(GuardErrorKind.NotAllowed, DeniedMessage(denied), denied) { Error = DeniedError(denied) };
            }

            if (code != raw.SQLITE_OK || statement is null || statement.IsInvalid)
            {
                throw code == raw.SQLITE_OK
                    ? new GuardRejectedException(GuardErrorKind.Invalid, "Enter a query.") { Error = UserError.Of("guard.empty") }
                    : Invalid(raw.sqlite3_errmsg(handle).utf8_to_string());
            }

            if (!IsOnlyComments(tail ?? string.Empty))
            {
                throw new GuardRejectedException(GuardErrorKind.MultipleStatements, "Only one statement is allowed.") { Error = UserError.Of("guard.multipleStatements") };
            }
        }

        public IReadOnlyList<object?>? Next()
        {
            var code = raw.sqlite3_step(_statement);
            if (code == raw.SQLITE_ROW)
            {
                return [.. Enumerable.Range(0, Columns.Count).Select(Value)];
            }

            if (code == raw.SQLITE_DONE)
            {
                return null;
            }

            if (code == raw.SQLITE_INTERRUPT && !_cancellationToken.IsCancellationRequested)
            {
                var seconds = _policy.Timeout.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture);
                throw new GuardRejectedException(GuardErrorKind.Timeout, $"The query ran longer than {seconds} seconds.", []) { Error = UserError.Of("guard.timeout", ("seconds", seconds)) };
            }

            _cancellationToken.ThrowIfCancellationRequested();
            throw Invalid(raw.sqlite3_errmsg(_connection.Handle!).utf8_to_string());
        }

        public async ValueTask DisposeAsync()
        {
            _clock.Stop();
            _statement.Dispose();
            await _connection.DisposeAsync();
        }

        private static int Authorize(AuthorizerRequest request, HashSet<string> allowedTables, List<GuardDecision> denied)
        {
            var allowed = IsAllowed(request, allowedTables);
            if (!allowed)
            {
                var target = request.Action == raw.SQLITE_READ ? $"{request.First}.{request.Second}" : request.Second ?? request.First;
                denied.Add(new GuardDecision(ActionNames.GetValueOrDefault(request.Action, $"ACTION {request.Action}"), target, false));
            }

            return allowed ? raw.SQLITE_OK : raw.SQLITE_DENY;
        }

        /// <summary>
        /// Reads of a database table need the table to be allowed; reads without a database are reads of a common table
        /// expression the query defines itself (its rows come from allowed tables).
        /// </summary>
        private static bool IsAllowed(AuthorizerRequest request, HashSet<string> allowedTables) => request.Action switch
        {
            raw.SQLITE_SELECT or raw.SQLITE_RECURSIVE => true,
            raw.SQLITE_READ => string.IsNullOrEmpty(request.Database) || (request.First is not null && string.Equals(request.Database, "main", StringComparison.Ordinal) && allowedTables.Contains(request.First)),
            raw.SQLITE_FUNCTION => request.Second is not null && AllowedFunctions.Contains(request.Second),
            _ => false,
        };

        /// <summary>An invalid query: SQLite's own message for the model, the same detail in a coded error for the UI.</summary>
        private static GuardRejectedException Invalid(string detail) =>
            new(GuardErrorKind.Invalid, detail, []) { Error = UserError.Of("guard.invalid", ("detail", detail)) };

        private static UserError DeniedError(List<GuardDecision> denied)
        {
            var first = denied.FirstOrDefault();
            return first?.Action switch
            {
                "READ" => UserError.Of("guard.readsTable", ("table", first.Target?.Split('.')[0] ?? string.Empty)),
                "FUNCTION" => UserError.Of("guard.function", ("name", first.Target ?? string.Empty)),
                null => UserError.Of("guard.notAllowed"),
                _ => UserError.Of("guard.action", ("action", first.Action)),
            };
        }

        private static string DeniedMessage(List<GuardDecision> denied)
        {
            var first = denied.FirstOrDefault();
            return first?.Action switch
            {
                "READ" => $"The query reads {first.Target?.Split('.')[0]}, which it may not use.",
                "FUNCTION" => $"The function {first.Target} is not allowed.",
                null => "The query is not allowed.",
                _ => $"{first.Action} is not allowed; only reading queries can run.",
            };
        }

        private object? Value(int index) => raw.sqlite3_column_type(_statement, index) switch
        {
            raw.SQLITE_INTEGER => raw.sqlite3_column_int64(_statement, index),
            raw.SQLITE_FLOAT => raw.sqlite3_column_double(_statement, index),
            raw.SQLITE_TEXT => raw.sqlite3_column_text(_statement, index).utf8_to_string(),
            raw.SQLITE_BLOB => raw.sqlite3_column_blob(_statement, index).ToArray(),
            _ => null,
        };
    }
}
