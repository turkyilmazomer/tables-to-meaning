namespace TablesToMeaning.Domain.Schema;

/// <summary>A column as declared in the database schema.</summary>
/// <param name="Name">Column name.</param>
/// <param name="DeclaredType">Declared SQL type (may be empty in SQLite).</param>
/// <param name="IsNullable">Whether the column allows NULL.</param>
/// <param name="PrimaryKeyOrdinal">1-based position in the primary key, or 0 when not part of it.</param>
/// <param name="IsUnique">Whether a single-column unique constraint or index covers the column.</param>
public sealed record ColumnInfo(string Name, string DeclaredType, bool IsNullable, int PrimaryKeyOrdinal, bool IsUnique)
{
    /// <summary>Gets a value indicating whether the column is part of the primary key.</summary>
    public bool IsPrimaryKey => PrimaryKeyOrdinal > 0;
}
