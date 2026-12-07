using Microsoft.Data.Sqlite;
using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Infrastructure.Sqlite;

/// <summary>Reads the schema from <c>sqlite_schema</c> and the table-valued pragma functions. Views and virtual tables are skipped.</summary>
internal sealed class SqliteSchemaReader : ISchemaReader
{
    private const string TablesSql = """
        SELECT name FROM sqlite_schema
        WHERE type = 'table' AND name NOT LIKE 'sqlite\_%' ESCAPE '\'
          AND COALESCE(sql, '') NOT LIKE 'CREATE VIRTUAL TABLE%'
        ORDER BY name;
        """;

    private const string ColumnsSql = """SELECT name, type, "notnull", pk FROM pragma_table_info($table) ORDER BY cid;""";

    private const string UniqueColumnsSql = """
        SELECT ii.name FROM pragma_index_list($table) AS il
        JOIN pragma_index_info(il.name) AS ii
        WHERE il."unique" = 1
        GROUP BY il.name HAVING COUNT(*) = 1;
        """;

    // Result column ordinals of ColumnsSql and ForeignKeysSql.
    private const int ColumnName = 0;
    private const int ColumnType = 1;
    private const int ColumnNotNull = 2;
    private const int ColumnPrimaryKey = 3;
    private const int ForeignKeyId = 0;
    private const int ForeignKeyTable = 1;
    private const int ForeignKeyFrom = 2;
    private const int ForeignKeyTo = 3;

    private const string ForeignKeysSql = """SELECT id, "table", "from", "to" FROM pragma_foreign_key_list($table) ORDER BY id, seq;""";

    public async Task<SchemaModel> ReadAsync(IngestedDatabase database, CancellationToken cancellationToken)
    {
        await using var connection = await SqliteDatabase.OpenReadOnlyAsync(database.Path, cancellationToken);

        var tables = new List<TableInfo>();
        foreach (var name in await ReadTableNamesAsync(connection, cancellationToken))
        {
            tables.Add(await ReadTableAsync(connection, name, cancellationToken));
        }

        var foreignKeys = new List<ForeignKeyInfo>();
        foreach (var table in tables)
        {
            foreignKeys.AddRange(await ReadForeignKeysAsync(connection, table, tables, cancellationToken));
        }

        return new SchemaModel(tables, foreignKeys);
    }

    private static async Task<List<string>> ReadTableNamesAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = SqliteDatabase.CreateCommand(connection, TablesSql);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var names = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    private static async Task<TableInfo> ReadTableAsync(SqliteConnection connection, string table, CancellationToken cancellationToken)
    {
        var uniqueColumns = await ReadUniqueColumnsAsync(connection, table, cancellationToken);
        var columns = new List<ColumnInfo>();
        await using (var command = SqliteDatabase.CreateCommand(connection, ColumnsSql, ("$table", table)))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var name = reader.GetString(ColumnName);
                var primaryKeyOrdinal = (int)reader.GetInt64(ColumnPrimaryKey);
                columns.Add(new ColumnInfo(
                    Name: name,
                    DeclaredType: reader.IsDBNull(ColumnType) ? string.Empty : reader.GetString(ColumnType),
                    IsNullable: reader.GetInt64(ColumnNotNull) == 0 && primaryKeyOrdinal == 0,
                    PrimaryKeyOrdinal: primaryKeyOrdinal,
                    IsUnique: uniqueColumns.Contains(name)));
            }
        }

        if (columns.Count(column => column.IsPrimaryKey) == 1)
        {
            columns = [.. columns.Select(column => column.IsPrimaryKey ? column with { IsUnique = true } : column)];
        }

        await using var count = SqliteDatabase.CreateCommand(connection, $"SELECT COUNT(*) FROM {SqliteDatabase.Quote(table)};");
        var rowCount = await SqliteDatabase.ScalarInt64Async(count, cancellationToken);
        return new TableInfo(table, columns, rowCount);
    }

    private static async Task<HashSet<string>> ReadUniqueColumnsAsync(SqliteConnection connection, string table, CancellationToken cancellationToken)
    {
        await using var command = SqliteDatabase.CreateCommand(connection, UniqueColumnsSql, ("$table", table));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(cancellationToken))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    private static async Task<List<ForeignKeyInfo>> ReadForeignKeysAsync(
        SqliteConnection connection,
        TableInfo table,
        IReadOnlyList<TableInfo> tables,
        CancellationToken cancellationToken)
    {
        var rows = new List<(long Id, string ToTable, string From, string? To)>();
        await using (var command = SqliteDatabase.CreateCommand(connection, ForeignKeysSql, ("$table", table.Name)))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add((
                    reader.GetInt64(ForeignKeyId),
                    reader.GetString(ForeignKeyTable),
                    reader.GetString(ForeignKeyFrom),
                    reader.IsDBNull(ForeignKeyTo) ? null : reader.GetString(ForeignKeyTo)));
            }
        }

        return [.. rows.GroupBy(row => row.Id).Select(group => ToForeignKey(table, [.. group], tables))];
    }

    private static ForeignKeyInfo ToForeignKey(TableInfo table, List<(long Id, string ToTable, string From, string? To)> rows, IReadOnlyList<TableInfo> tables)
    {
        var target = tables.FirstOrDefault(candidate => string.Equals(candidate.Name, rows[0].ToTable, StringComparison.OrdinalIgnoreCase));
        var toTable = target?.Name ?? rows[0].ToTable;
        var fromColumns = rows.Select(row => row.From).ToList();

        // A NULL "to" column means the foreign key references the target's primary key.
        var targetKey = target?.GetPrimaryKey().Select(column => column.Name).ToList() ?? [];
        var toColumns = rows.Select((row, index) => row.To ?? (index < targetKey.Count ? targetKey[index] : string.Empty)).ToList();

        return new ForeignKeyInfo(
            ForeignKeyInfo.CreateId(table.Name, fromColumns, toTable, toColumns),
            table.Name,
            fromColumns,
            toTable,
            toColumns,
            Provenance.Direct(Evidence.Coded("declared-foreign-key", RuleReason.Of("fk.declared", ("table", table.Name), ("columns", string.Join(", ", fromColumns))))));
    }
}
