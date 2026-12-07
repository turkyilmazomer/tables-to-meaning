using System.Globalization;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Guided.Rules;

/// <summary>
/// Step 1 rules, applied in order (first match wins):
/// C1 link table — the primary key is exactly two columns, both foreign keys, and there are no other columns;
/// C2 enumeration — 1 to <see cref="EnumerationMaxRows"/> rows, a single non-key text column, no outgoing foreign keys,
/// and referenced by at least one table that is not itself link-table shaped;
/// C3 concept — everything else.
/// </summary>
public static class ClassificationRules
{
    /// <summary>Largest row count for an enumeration.</summary>
    public const int EnumerationMaxRows = 50;

    private const int LinkKeyColumns = 2;

    /// <summary>Proposes a role for a table.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="table">The table.</param>
    /// <returns>The proposed role and the rule that fired.</returns>
    public static RuleOutcome Suggest(SchemaModel schema, TableInfo table)
    {
        if (IsLinkShaped(schema, table))
        {
            return Outcome(TableRole.LinkTable, "C1", RuleReason.Of("classify.linkTable", ("columns", string.Join(", ", table.GetPrimaryKey().Select(column => column.Name)))));
        }

        if (IsEnumerationShaped(schema, table, out var labelColumn))
        {
            return Outcome(TableRole.Enumeration, "C2", RuleReason.Of("classify.enumeration", ("rows", table.RowCount.ToString(CultureInfo.InvariantCulture)), ("column", labelColumn)));
        }

        return Outcome(TableRole.Concept, "C3", DescribeConcept(schema, table));
    }

    /// <summary>Returns whether a table has the shape of a link table (rule C1).</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="table">The table.</param>
    /// <returns><see langword="true"/> for link-table shape.</returns>
    public static bool IsLinkShaped(SchemaModel schema, TableInfo table)
    {
        var key = table.GetPrimaryKey();
        return key.Count == LinkKeyColumns
            && table.Columns.Count == LinkKeyColumns
            && key.All(column => ForeignKeyColumns(schema, table).Contains(column.Name))
            && GuidedItemCatalog.LinkKeys(schema, table).Count == LinkKeyColumns;
    }

    private static bool IsEnumerationShaped(SchemaModel schema, TableInfo table, out string labelColumn)
    {
        labelColumn = string.Empty;
        var nonKey = table.Columns.Where(column => !column.IsPrimaryKey).ToList();
        if (table.RowCount is < 1 or > EnumerationMaxRows || nonKey.Count != 1 || SqlTypeMapper.ToXsd(nonKey[0].DeclaredType) != XsdDatatype.XsdString)
        {
            return false;
        }

        var hasOutgoing = schema.ForeignKeys.Any(foreignKey => SameTable(foreignKey.FromTable, table.Name));
        var referencedByNonLink = schema.ForeignKeys
            .Where(foreignKey => SameTable(foreignKey.ToTable, table.Name) && !SameTable(foreignKey.FromTable, table.Name))
            .Select(foreignKey => schema.FindTable(foreignKey.FromTable))
            .Any(referrer => referrer is not null && !IsLinkShaped(schema, referrer));
        labelColumn = nonKey[0].Name;
        return !hasOutgoing && referencedByNonLink;
    }

    private static RuleReason DescribeConcept(SchemaModel schema, TableInfo table)
    {
        var attributes = table.Columns.Count(column => !column.IsPrimaryKey && !ForeignKeyColumns(schema, table).Contains(column.Name));
        return RuleReason.Of("classify.concept", ("rows", table.RowCount.ToString(CultureInfo.InvariantCulture)), ("attributes", attributes.ToString(CultureInfo.InvariantCulture)));
    }

    private static HashSet<string> ForeignKeyColumns(SchemaModel schema, TableInfo table) =>
        schema.ForeignKeys
            .Where(foreignKey => SameTable(foreignKey.FromTable, table.Name))
            .SelectMany(foreignKey => foreignKey.FromColumns)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool SameTable(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static RuleOutcome Outcome(TableRole role, string rule, RuleReason reason) => new(new DecisionValue(Role: role), rule, [reason]);
}
