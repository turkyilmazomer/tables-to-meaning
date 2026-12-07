using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Api.Contracts;

/// <summary>A session's schema with column profiles.</summary>
/// <param name="Tables">Tables.</param>
/// <param name="ForeignKeys">Declared and inferred foreign keys.</param>
public sealed record SchemaDto(IReadOnlyList<TableDto> Tables, IReadOnlyList<ForeignKeyDto> ForeignKeys)
{
    /// <summary>Maps a session schema, merging profiles into columns.</summary>
    /// <param name="sessionSchema">The schema and profiles.</param>
    /// <returns>The DTO.</returns>
    public static SchemaDto From(SessionSchema sessionSchema)
    {
        var profiles = sessionSchema.Profiles.ToDictionary(profile => profile.Table, StringComparer.Ordinal);
        return new SchemaDto(
            [.. sessionSchema.Schema.Tables.Select(table => TableDto.From(table, profiles.GetValueOrDefault(table.Name)))],
            [.. sessionSchema.Schema.ForeignKeys.Select(ForeignKeyDto.From)]);
    }
}

/// <summary>A table.</summary>
/// <param name="Name">Name.</param>
/// <param name="RowCount">Row count.</param>
/// <param name="Columns">Columns with profiles.</param>
public sealed record TableDto(string Name, long RowCount, IReadOnlyList<ColumnDto> Columns)
{
    /// <summary>Maps a table.</summary>
    /// <param name="table">The table.</param>
    /// <param name="profile">Its profile, if available.</param>
    /// <returns>The DTO.</returns>
    public static TableDto From(TableInfo table, TableProfile? profile)
    {
        var columnProfiles = profile?.Columns.ToDictionary(column => column.Column, StringComparer.Ordinal) ?? [];
        return new TableDto(
            table.Name,
            table.RowCount,
            [.. table.Columns.Select(column => new ColumnDto(
                column.Name,
                column.DeclaredType,
                column.IsNullable,
                column.IsPrimaryKey,
                column.IsUnique,
                columnProfiles.TryGetValue(column.Name, out var columnProfile) ? ColumnProfileDto.From(columnProfile) : null))]);
    }
}

/// <summary>A column.</summary>
/// <param name="Name">Name.</param>
/// <param name="DeclaredType">Declared SQL type.</param>
/// <param name="Nullable">Whether NULL is allowed.</param>
/// <param name="PrimaryKey">Whether it is part of the primary key.</param>
/// <param name="Unique">Whether it is unique on its own.</param>
/// <param name="Profile">Value profile.</param>
public sealed record ColumnDto(string Name, string DeclaredType, bool Nullable, bool PrimaryKey, bool Unique, ColumnProfileDto? Profile);

/// <summary>Column value statistics.</summary>
/// <param name="NullRatio">Share of NULLs.</param>
/// <param name="DistinctCount">Distinct non-null values.</param>
/// <param name="Min">Minimum.</param>
/// <param name="Max">Maximum.</param>
/// <param name="TopValues">Most frequent values.</param>
/// <param name="Pattern">Detected pattern.</param>
public sealed record ColumnProfileDto(double NullRatio, long DistinctCount, string? Min, string? Max, IReadOnlyList<string> TopValues, ValuePattern Pattern)
{
    /// <summary>Maps a column profile.</summary>
    /// <param name="profile">The profile.</param>
    /// <returns>The DTO.</returns>
    public static ColumnProfileDto From(ColumnProfile profile) =>
        new(profile.NullRatio, profile.DistinctCount, profile.Min, profile.Max, profile.TopValues, profile.Pattern);
}

/// <summary>A foreign key.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="FromTable">Referencing table.</param>
/// <param name="FromColumns">Referencing columns.</param>
/// <param name="ToTable">Referenced table.</param>
/// <param name="ToColumns">Referenced columns.</param>
/// <param name="Provenance">Declared or inferred, with evidence.</param>
public sealed record ForeignKeyDto(
    string Id,
    string FromTable,
    IReadOnlyList<string> FromColumns,
    string ToTable,
    IReadOnlyList<string> ToColumns,
    ProvenanceDto Provenance)
{
    /// <summary>Maps a foreign key.</summary>
    /// <param name="foreignKey">The foreign key.</param>
    /// <returns>The DTO.</returns>
    public static ForeignKeyDto From(ForeignKeyInfo foreignKey) => new(
        foreignKey.Id,
        foreignKey.FromTable,
        foreignKey.FromColumns,
        foreignKey.ToTable,
        foreignKey.ToColumns,
        ProvenanceDto.From(foreignKey.Provenance));
}
