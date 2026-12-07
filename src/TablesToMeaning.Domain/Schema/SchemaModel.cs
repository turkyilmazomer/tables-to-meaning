namespace TablesToMeaning.Domain.Schema;

/// <summary>The relational schema of a database: tables and foreign keys.</summary>
/// <param name="Tables">Tables ordered by name.</param>
/// <param name="ForeignKeys">Declared and inferred foreign keys.</param>
public sealed record SchemaModel(IReadOnlyList<TableInfo> Tables, IReadOnlyList<ForeignKeyInfo> ForeignKeys)
{
    /// <summary>Finds a table by name (case-insensitive).</summary>
    /// <param name="name">The table name.</param>
    /// <returns>The table, or <see langword="null"/> when absent.</returns>
    public TableInfo? FindTable(string name) =>
        Tables.FirstOrDefault(table => string.Equals(table.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Returns a copy with additional foreign keys appended.</summary>
    /// <param name="additional">Foreign keys to add.</param>
    /// <returns>The extended schema.</returns>
    public SchemaModel WithForeignKeys(IEnumerable<ForeignKeyInfo> additional) =>
        this with { ForeignKeys = [.. ForeignKeys, .. additional] };
}
