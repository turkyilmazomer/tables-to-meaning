using System.Text;
using OntologyPlayground.Domain.Metrics;
using OntologyPlayground.Domain.Schema;

namespace OntologyPlayground.Application.Querying;

/// <summary>
/// Writes a schema as CREATE TABLE statements for the schema-only condition: columns with their declared types,
/// primary keys, NOT NULL, and the foreign keys the database declares (references the application inferred are left
/// out, as a plain DDL dump would).
/// </summary>
public static class SchemaDdl
{
    /// <summary>Writes the statements.</summary>
    /// <param name="schema">The schema.</param>
    /// <returns>One statement per table, in name order.</returns>
    public static string Write(SchemaModel schema)
    {
        var builder = new StringBuilder();
        foreach (var table in schema.Tables.OrderBy(table => table.Name, StringComparer.Ordinal))
        {
            var lines = table.Columns.Select(column => Column(column, table.GetPrimaryKey().Count == 1)).ToList();
            var key = table.GetPrimaryKey();
            if (key.Count > 1)
            {
                lines.Add($"PRIMARY KEY ({string.Join(", ", key.Select(column => SqlIdentifier.QuoteIfNeeded(column.Name)))})");
            }

            lines.AddRange(schema.ForeignKeys
                .Where(foreignKey => !foreignKey.IsInferred && string.Equals(foreignKey.FromTable, table.Name, StringComparison.OrdinalIgnoreCase))
                .Select(foreignKey => $"FOREIGN KEY ({Names(foreignKey.FromColumns)}) REFERENCES {SqlIdentifier.QuoteIfNeeded(foreignKey.ToTable)} ({Names(foreignKey.ToColumns)})"));
            builder.Append("CREATE TABLE ").Append(SqlIdentifier.QuoteIfNeeded(table.Name)).Append(" (\n  ")
                .AppendJoin(",\n  ", lines)
                .Append("\n);\n");
        }

        return builder.ToString();
    }

    private static string Column(ColumnInfo column, bool singleKey)
    {
        var parts = new List<string> { SqlIdentifier.QuoteIfNeeded(column.Name) };
        if (column.DeclaredType.Length > 0)
        {
            parts.Add(column.DeclaredType);
        }

        if (column.IsPrimaryKey && singleKey)
        {
            parts.Add("PRIMARY KEY");
        }
        else if (!column.IsNullable)
        {
            parts.Add("NOT NULL");
        }

        return string.Join(' ', parts);
    }

    private static string Names(IEnumerable<string> columns) => string.Join(", ", columns.Select(SqlIdentifier.QuoteIfNeeded));
}
