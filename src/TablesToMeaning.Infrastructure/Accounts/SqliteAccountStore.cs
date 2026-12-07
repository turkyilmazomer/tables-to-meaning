using System.Globalization;
using Microsoft.Data.Sqlite;
using TablesToMeaning.Application.Accounts;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Infrastructure.Accounts;

/// <summary>
/// Accounts in one SQLite file next to the saved data. The rules that must hold under concurrency (a link works once,
/// an account keeps at most N ontologies, a session has one owner, the daily e-mail budget) run inside one statement or
/// one immediate transaction. Times are stored as UTC round-trip strings, so they compare as text.
/// </summary>
internal sealed class SqliteAccountStore : IAccountStore
{
    private const int SchemaVersion = 1;

    private const string Schema = """
        PRAGMA journal_mode = WAL;
        CREATE TABLE IF NOT EXISTS schema_version (version INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS accounts (
            id TEXT PRIMARY KEY,
            email TEXT NOT NULL UNIQUE,
            created_at TEXT NOT NULL,
            activated_at TEXT NULL,
            last_sign_in_at TEXT NULL);
        CREATE TABLE IF NOT EXISTS sign_in_links (
            token_hash TEXT PRIMARY KEY,
            account_id TEXT NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
            created_at TEXT NOT NULL,
            expires_at TEXT NOT NULL,
            used_at TEXT NULL);
        CREATE INDEX IF NOT EXISTS sign_in_links_account ON sign_in_links (account_id, created_at);
        CREATE TABLE IF NOT EXISTS saved_ontologies (
            session_id TEXT PRIMARY KEY,
            account_id TEXT NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
            name TEXT NOT NULL,
            saved_at TEXT NOT NULL);
        CREATE INDEX IF NOT EXISTS saved_ontologies_account ON saved_ontologies (account_id);
        CREATE TABLE IF NOT EXISTS email_days (day TEXT PRIMARY KEY, count INTEGER NOT NULL);
        """;

    private readonly string _connectionString;
    private readonly TimeProvider _time;

    public SqliteAccountStore(DataPaths paths, TimeProvider time)
    {
        _time = time;
        Directory.CreateDirectory(Path.GetDirectoryName(paths.AccountsDatabase)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = paths.AccountsDatabase, Mode = SqliteOpenMode.ReadWriteCreate }.ToString();
        using var connection = Open();
        Execute(connection, Schema);
        using var version = connection.CreateCommand();
        version.CommandText = "SELECT COUNT(*) FROM schema_version";
        if (Convert.ToInt64(version.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
        {
            Execute(connection, $"INSERT INTO schema_version (version) VALUES ({SchemaVersion.ToString(CultureInfo.InvariantCulture)})");
        }
    }

    public Task<Account?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        QueryAccountAsync("SELECT id, email, created_at, activated_at, last_sign_in_at FROM accounts WHERE email = $value", email, cancellationToken);

    public Task<Account?> FindAsync(string accountId, CancellationToken cancellationToken) =>
        QueryAccountAsync("SELECT id, email, created_at, activated_at, last_sign_in_at FROM accounts WHERE id = $value", accountId, cancellationToken);

    public async Task SaveAccountAsync(Account account, CancellationToken cancellationToken)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO accounts (id, email, created_at, activated_at, last_sign_in_at) VALUES ($id, $email, $created, $activated, $signIn)
            ON CONFLICT (id) DO UPDATE SET activated_at = excluded.activated_at, last_sign_in_at = excluded.last_sign_in_at
            """;
        command.Parameters.AddWithValue("$id", account.Id);
        command.Parameters.AddWithValue("$email", account.Email);
        command.Parameters.AddWithValue("$created", Text(account.CreatedAt));
        command.Parameters.AddWithValue("$activated", (object?)TextOrNull(account.ActivatedAt) ?? DBNull.Value);
        command.Parameters.AddWithValue("$signIn", (object?)TextOrNull(account.LastSignInAt) ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task DeleteAccountAsync(string accountId, CancellationToken cancellationToken)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM accounts WHERE id = $id";
        command.Parameters.AddWithValue("$id", accountId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task AddLinkAsync(SignInLink link, CancellationToken cancellationToken)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO sign_in_links (token_hash, account_id, created_at, expires_at) VALUES ($hash, $account, $created, $expires)";
        command.Parameters.AddWithValue("$hash", link.TokenHash);
        command.Parameters.AddWithValue("$account", link.AccountId);
        command.Parameters.AddWithValue("$created", Text(_time.GetUtcNow()));
        command.Parameters.AddWithValue("$expires", Text(link.ExpiresAt));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<string?> UseLinkAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE sign_in_links SET used_at = $now
            WHERE token_hash = $hash AND used_at IS NULL AND expires_at > $now
            RETURNING account_id
            """;
        command.Parameters.AddWithValue("$hash", tokenHash);
        command.Parameters.AddWithValue("$now", Text(now));
        return await command.ExecuteScalarAsync(cancellationToken) as string;
    }

    public async Task<int> CountLinksSinceAsync(string accountId, DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sign_in_links WHERE account_id = $account AND created_at >= $since";
        command.Parameters.AddWithValue("$account", accountId);
        command.Parameters.AddWithValue("$since", Text(since));
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
    }

    public async Task<bool> TryCountEmailAsync(string day, int budget, CancellationToken cancellationToken)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO email_days (day, count) VALUES ($day, 1)
            ON CONFLICT (day) DO UPDATE SET count = count + 1 WHERE count < $budget
            RETURNING count
            """;
        command.Parameters.AddWithValue("$day", day);
        command.Parameters.AddWithValue("$budget", budget);
        return await command.ExecuteScalarAsync(cancellationToken) is not null && budget > 0;
    }

    public async Task<IReadOnlyList<SavedOntology>> ListOntologiesAsync(string accountId, CancellationToken cancellationToken)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT session_id, account_id, name, saved_at FROM saved_ontologies WHERE account_id = $account ORDER BY saved_at";
        command.Parameters.AddWithValue("$account", accountId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var result = new List<SavedOntology>();
        while (await reader.ReadAsync(cancellationToken))
        {
            if (SessionId.TryParse(reader.GetString(0), out var sessionId))
            {
                result.Add(new SavedOntology(sessionId, reader.GetString(reader.GetOrdinal("account_id")), reader.GetString(reader.GetOrdinal("name")), Parse(reader.GetString(reader.GetOrdinal("saved_at")))));
            }
        }

        return result;
    }

    public async Task<SaveOutcome> TrySaveOntologyAsync(SavedOntology ontology, int maxPerAccount, CancellationToken cancellationToken)
    {
        await using var connection = Open();
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var owner = await ScalarAsync(connection, transaction, "SELECT account_id FROM saved_ontologies WHERE session_id = $value", ontology.SessionId.Value, cancellationToken) as string;
        if (owner is not null)
        {
            return owner == ontology.AccountId ? SaveOutcome.Saved : SaveOutcome.OwnedByOther;
        }

        var count = Convert.ToInt32(await ScalarAsync(connection, transaction, "SELECT COUNT(*) FROM saved_ontologies WHERE account_id = $value", ontology.AccountId, cancellationToken), CultureInfo.InvariantCulture);
        if (count >= maxPerAccount)
        {
            return SaveOutcome.QuotaReached;
        }

        await using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT INTO saved_ontologies (session_id, account_id, name, saved_at) VALUES ($session, $account, $name, $saved)";
        insert.Parameters.AddWithValue("$session", ontology.SessionId.Value);
        insert.Parameters.AddWithValue("$account", ontology.AccountId);
        insert.Parameters.AddWithValue("$name", ontology.Name);
        insert.Parameters.AddWithValue("$saved", Text(ontology.SavedAt));
        await insert.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return SaveOutcome.Saved;
    }

    public async Task<bool> RemoveOntologyAsync(string accountId, SessionId sessionId, CancellationToken cancellationToken)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM saved_ontologies WHERE session_id = $session AND account_id = $account";
        command.Parameters.AddWithValue("$session", sessionId.Value);
        command.Parameters.AddWithValue("$account", accountId);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<string?> OwnerOfAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        await using var connection = Open();
        return await ScalarAsync(connection, null, "SELECT account_id FROM saved_ontologies WHERE session_id = $value", sessionId.Value, cancellationToken) as string;
    }

    public async Task<IReadOnlySet<SessionId>> AllSavedAsync(CancellationToken cancellationToken)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT session_id FROM saved_ontologies";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var result = new HashSet<SessionId>();
        while (await reader.ReadAsync(cancellationToken))
        {
            if (SessionId.TryParse(reader.GetString(0), out var sessionId))
            {
                result.Add(sessionId);
            }
        }

        return result;
    }

    private static string Text(DateTimeOffset value) => value.UtcDateTime.ToString("o", CultureInfo.InvariantCulture);

    private static string? TextOrNull(DateTimeOffset? value) => value is { } time ? Text(time) : null;

    private static DateTimeOffset Parse(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    private static DateTimeOffset? ParseOrNull(SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : Parse(reader.GetString(ordinal));

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static async Task<object?> ScalarAsync(SqliteConnection connection, SqliteTransaction? transaction, string sql, string value, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("$value", value);
        return await command.ExecuteScalarAsync(cancellationToken);
    }

    private async Task<Account?> QueryAccountAsync(string sql, string value, CancellationToken cancellationToken)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$value", value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new Account(
                reader.GetString(reader.GetOrdinal("id")),
                reader.GetString(reader.GetOrdinal("email")),
                Parse(reader.GetString(reader.GetOrdinal("created_at"))),
                ParseOrNull(reader, reader.GetOrdinal("activated_at")),
                ParseOrNull(reader, reader.GetOrdinal("last_sign_in_at")))
            : null;
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        Execute(connection, "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;");
        return connection;
    }
}
