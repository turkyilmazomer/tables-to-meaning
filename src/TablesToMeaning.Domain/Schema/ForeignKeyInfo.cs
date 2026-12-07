
namespace TablesToMeaning.Domain.Schema;

/// <summary>A foreign key, either declared in the schema or inferred from names and values.</summary>
/// <param name="Id">Stable identifier, for example <c>InvoiceLine.TrackId->Track.TrackId</c>.</param>
/// <param name="FromTable">Referencing table.</param>
/// <param name="FromColumns">Referencing columns.</param>
/// <param name="ToTable">Referenced table.</param>
/// <param name="ToColumns">Referenced columns.</param>
/// <param name="Provenance">Declared (direct mapping) or inferred, with evidence.</param>
public sealed record ForeignKeyInfo(
    string Id,
    string FromTable,
    IReadOnlyList<string> FromColumns,
    string ToTable,
    IReadOnlyList<string> ToColumns,
    Provenance Provenance)
{
    /// <summary>Builds the canonical identifier for a foreign key.</summary>
    /// <param name="fromTable">Referencing table.</param>
    /// <param name="fromColumns">Referencing columns.</param>
    /// <param name="toTable">Referenced table.</param>
    /// <param name="toColumns">Referenced columns.</param>
    /// <returns>The identifier.</returns>
    public static string CreateId(string fromTable, IEnumerable<string> fromColumns, string toTable, IEnumerable<string> toColumns) =>
        $"{fromTable}.{string.Join(',', fromColumns)}->{toTable}.{string.Join(',', toColumns)}";

    /// <summary>Gets a value indicating whether the foreign key references its own table.</summary>
    public bool IsSelfReference => string.Equals(FromTable, ToTable, StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets a value indicating whether the foreign key was inferred rather than declared.</summary>
    public bool IsInferred => Provenance.Kind == ProvenanceKind.Inferred;
}
