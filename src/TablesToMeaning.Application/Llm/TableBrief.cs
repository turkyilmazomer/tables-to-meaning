using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Domain.Suggestions;

namespace TablesToMeaning.Application.Llm;

/// <summary>
/// Everything sent to the model about one table, plus the references it may cite as evidence.
/// Built once and used both for the prompt and for validating the answer.
/// </summary>
/// <param name="Table">The table.</param>
/// <param name="Policy">What may be sent.</param>
/// <param name="Outgoing">Foreign keys of this table (declared or inferred).</param>
/// <param name="Incoming">Foreign keys pointing to this table.</param>
/// <param name="Neighbors">Directly connected tables.</param>
/// <param name="Profile">Column profiles of this table (null when not available).</param>
/// <param name="NeighborLabels">Labels already suggested for neighbors.</param>
/// <param name="OtherTables">The remaining tables (name, rows and key only), so undeclared references can be proposed.</param>
public sealed record TableBrief(
    TableInfo Table,
    LlmDataPolicy Policy,
    IReadOnlyList<ForeignKeyInfo> Outgoing,
    IReadOnlyList<ForeignKeyInfo> Incoming,
    IReadOnlyList<TableInfo> Neighbors,
    TableProfile? Profile,
    IReadOnlyDictionary<string, string> NeighborLabels,
    IReadOnlyList<TableInfo> OtherTables)
{
    /// <summary>Builds the brief for a table.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="profiles">Column profiles.</param>
    /// <param name="table">The table.</param>
    /// <param name="policy">What may be sent.</param>
    /// <param name="labels">Labels suggested so far, by table.</param>
    /// <returns>The brief.</returns>
    public static TableBrief Create(
        SchemaModel schema,
        IReadOnlyList<TableProfile> profiles,
        TableInfo table,
        LlmDataPolicy policy,
        IReadOnlyDictionary<string, string> labels)
    {
        static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        var outgoing = schema.ForeignKeys.Where(foreignKey => Same(foreignKey.FromTable, table.Name)).OrderBy(foreignKey => foreignKey.Id, StringComparer.Ordinal).ToList();
        var incoming = schema.ForeignKeys.Where(foreignKey => Same(foreignKey.ToTable, table.Name) && !Same(foreignKey.FromTable, table.Name)).OrderBy(foreignKey => foreignKey.Id, StringComparer.Ordinal).ToList();
        var neighborNames = outgoing.Select(foreignKey => foreignKey.ToTable).Concat(incoming.Select(foreignKey => foreignKey.FromTable))
            .Where(name => !Same(name, table.Name))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        var neighbors = neighborNames.Select(schema.FindTable).OfType<TableInfo>().OrderBy(neighbor => neighbor.Name, StringComparer.Ordinal).ToList();
        var neighborLabels = neighbors
            .Where(neighbor => labels.ContainsKey(neighbor.Name))
            .ToDictionary(neighbor => neighbor.Name, neighbor => labels[neighbor.Name], StringComparer.OrdinalIgnoreCase);
        var profile = profiles.FirstOrDefault(candidate => Same(candidate.Table, table.Name));
        var others = schema.Tables
            .Where(other => !Same(other.Name, table.Name) && !neighbors.Exists(neighbor => Same(neighbor.Name, other.Name)))
            .OrderBy(other => other.Name, StringComparer.Ordinal)
            .ToList();
        return new TableBrief(table, policy, outgoing, incoming, neighbors, profile, neighborLabels, others);
    }

    /// <summary>Gets the step 3 item identifier of a foreign key (<c>Table.Column</c>).</summary>
    /// <param name="foreignKey">The foreign key.</param>
    /// <returns>The identifier.</returns>
    public static string Target(ForeignKeyInfo foreignKey) => $"{foreignKey.FromTable}.{string.Join(',', foreignKey.FromColumns)}";

    /// <summary>Gets a value indicating whether this table has two foreign keys, the minimum for a link table.</summary>
    public bool CanBeLinkTable => Outgoing.Count >= 2;
}
