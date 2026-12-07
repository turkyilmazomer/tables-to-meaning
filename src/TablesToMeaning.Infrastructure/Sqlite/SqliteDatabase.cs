using System.Globalization;
using Microsoft.Data.Sqlite;

namespace TablesToMeaning.Infrastructure.Sqlite;

/// <summary>
/// Opens user databases read-only and immutable, and centralizes the one unavoidable form of dynamic SQL:
/// table and column identifiers (which SQLite cannot bind as parameters) are always quoted here.
/// </summary>
internal static class SqliteDatabase
{
    /// <summary>Opens a read-only, immutable connection (no locks, no journal, no writes).</summary>
    public static async Task<SqliteConnection> OpenReadOnlyAsync(string databasePath, CancellationToken cancellationToken)
    {
        var uri = new Uri(Path.GetFullPath(databasePath)).AbsoluteUri + "?immutable=1";
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = uri,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString();

        var connection = new SqliteConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Quotes an identifier for SQLite (<c>"name"</c>, embedded quotes doubled).</summary>
    public static string Quote(string identifier) =>
        "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    /// <summary>
    /// Creates a command whose text embeds identifiers. Callers must build <paramref name="sql"/> only from
    /// constant SQL and identifiers passed through <see cref="Quote"/>; values always go through parameters.
    /// </summary>
    public static SqliteCommand CreateCommand(SqliteConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        var command = connection.CreateCommand();
#pragma warning disable S2077 // Identifiers cannot be parameters; they are quoted via Quote() and values are bound.
        command.CommandText = sql;
#pragma warning restore S2077
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return command;
    }

    /// <summary>Executes a scalar query and converts the result to <see cref="long"/> (NULL → 0).</summary>
    public static async Task<long> ScalarInt64Async(SqliteCommand command, CancellationToken cancellationToken)
    {
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return value is null or DBNull ? 0 : Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }
}
