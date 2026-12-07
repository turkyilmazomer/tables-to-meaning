namespace TablesToMeaning.Domain.Schema;

/// <summary>A table as declared in the database schema.</summary>
/// <param name="Name">Table name.</param>
/// <param name="Columns">Columns in declaration order.</param>
/// <param name="RowCount">Number of rows.</param>
public sealed record TableInfo(string Name, IReadOnlyList<ColumnInfo> Columns, long RowCount)
{
    /// <summary>Returns the primary key columns in key order.</summary>
    /// <returns>The primary key columns (empty when the table has no declared primary key).</returns>
    public IReadOnlyList<ColumnInfo> GetPrimaryKey() =>
        [.. Columns.Where(column => column.IsPrimaryKey).OrderBy(column => column.PrimaryKeyOrdinal)];

    /// <summary>Finds a column by name (case-insensitive, as in SQLite).</summary>
    /// <param name="name">The column name.</param>
    /// <returns>The column, or <see langword="null"/> when absent.</returns>
    public ColumnInfo? FindColumn(string name) =>
        Columns.FirstOrDefault(column => string.Equals(column.Name, name, StringComparison.OrdinalIgnoreCase));
}
