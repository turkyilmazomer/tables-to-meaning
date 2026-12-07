using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Guided.Rules;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Guided;

/// <summary>
/// Lists the items of a step. Later steps depend on the user's earlier decisions, not on suggestions:
/// step 2 covers the tables classified as concepts or enumerations, step 3 the foreign keys between them plus every link table.
/// </summary>
public static class GuidedItemCatalog
{
    private const int LinkKeyCount = 2;

    /// <summary>Lists the items of a step.</summary>
    /// <param name="step">The step.</param>
    /// <param name="schema">The schema.</param>
    /// <param name="state">The guided state (roles from step 1).</param>
    /// <returns>Items in a stable order.</returns>
    public static IReadOnlyList<GuidedItem> ItemsFor(GuidedStepKind step, SchemaModel schema, GuidedSessionState state) => step switch
    {
        GuidedStepKind.ClassifyTables => [.. OrderedTables(schema).Select(TableItem)],
        GuidedStepKind.NameConcepts => [.. OrderedTables(schema).Where(table => state.RoleOf(table.Name) != TableRole.LinkTable).Select(TableItem)],
        GuidedStepKind.DefineRelationships => RelationshipItems(schema, state),
        GuidedStepKind.DefineMetrics => MetricItems(schema, state),
        _ => [],
    };

    /// <summary>Builds the identifier of a foreign key item (<c>Table.Column</c>; composite keys join columns with commas).</summary>
    /// <param name="foreignKey">The foreign key.</param>
    /// <returns>The identifier.</returns>
    public static string ForeignKeyTarget(ForeignKeyInfo foreignKey) =>
        $"{foreignKey.FromTable}.{string.Join(',', foreignKey.FromColumns)}";

    /// <summary>Returns the two foreign keys that make up a link table's primary key, or an empty list when it has fewer than two.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="table">The table.</param>
    /// <returns>Two foreign keys in primary key order, or empty.</returns>
    public static IReadOnlyList<ForeignKeyInfo> LinkKeys(SchemaModel schema, TableInfo table)
    {
        var keyOrder = table.GetPrimaryKey().Select(column => column.Name).ToList();
        var keys = schema.ForeignKeys
            .Where(foreignKey => string.Equals(foreignKey.FromTable, table.Name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(foreignKey => Position(keyOrder, foreignKey.FromColumns[0]))
            .ThenBy(foreignKey => foreignKey.Id, StringComparer.Ordinal)
            .Take(LinkKeyCount)
            .ToList();
        return keys.Count == LinkKeyCount ? keys : [];
    }

    private static List<GuidedItem> RelationshipItems(SchemaModel schema, GuidedSessionState state)
    {
        bool IsLink(string table) => state.RoleOf(table) == TableRole.LinkTable;

        var foreignKeyItems = schema.ForeignKeys
            .Where(foreignKey => !IsLink(foreignKey.FromTable) && !IsLink(foreignKey.ToTable))
            .Select(foreignKey => new GuidedItem(ForeignKeyTarget(foreignKey), GuidedItemKind.ForeignKey, schema.FindTable(foreignKey.FromTable), foreignKey, []));

        var linkItems = OrderedTables(schema)
            .Where(table => IsLink(table.Name))
            .Select(table => (Table: table, Keys: LinkKeys(schema, table)))
            .Where(link => link.Keys.Count == LinkKeyCount && link.Keys.All(key => !IsLink(key.ToTable)))
            .Select(link => new GuidedItem(link.Table.Name, GuidedItemKind.LinkTable, link.Table, null, link.Keys));

        return [.. foreignKeyItems.Concat(linkItems).OrderBy(item => item.TargetId, StringComparer.Ordinal)];
    }

    /// <summary>Rule candidates first, then the metrics the user added, in the order they were added.</summary>
    private static List<GuidedItem> MetricItems(SchemaModel schema, GuidedSessionState state)
    {
        var candidates = MetricRules.Candidates(schema, state)
            .Select(candidate => new GuidedItem(candidate.Id, GuidedItemKind.Metric, schema.FindTable(candidate.Proposal.Grain), null, [], candidate));
        var custom = state.Decisions
            .Where(decision => decision.Step == GuidedStepKind.DefineMetrics && decision.TargetId.StartsWith(MetricRules.CustomPrefix, StringComparison.Ordinal))
            .Select(decision => new GuidedItem(decision.TargetId, GuidedItemKind.Metric, schema.FindTable(decision.Value.Metric?.Grain ?? string.Empty), null, []));
        return [.. candidates, .. custom];
    }

    private static IEnumerable<TableInfo> OrderedTables(SchemaModel schema) =>
        schema.Tables.OrderBy(table => table.Name, StringComparer.Ordinal);

    private static GuidedItem TableItem(TableInfo table) => new(table.Name, GuidedItemKind.Table, table, null, []);

    private static int Position(List<string> keyOrder, string column)
    {
        var index = keyOrder.FindIndex(name => string.Equals(name, column, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? int.MaxValue : index;
    }
}
