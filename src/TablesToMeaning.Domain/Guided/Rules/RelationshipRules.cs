using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Guided.Rules;

/// <summary>
/// Step 3 rules: R1 name — strip an Id/ID/_id/Key suffix and prefix "has", otherwise keep the column name in camelCase;
/// R2 direction — the foreign key's direction; R3 functional — every non-self-referencing foreign key is single-valued;
/// R4 transitive — a self-referencing foreign key is proposed as transitive (and not functional);
/// R5 link table — many-to-many from the first key's target to the second, named "has" + the target's label, no characteristics;
/// R6 enumeration — when the target is an enumeration, the range is its concept scheme. No inverse name is proposed.
/// </summary>
public static class RelationshipRules
{
    private static readonly string[] IdentifierSuffixes = ["_id", "_ID", "Id", "ID", "_key", "Key"];

    /// <summary>Proposes a relationship for a foreign key.</summary>
    /// <param name="foreignKey">The foreign key.</param>
    /// <param name="state">The guided state (target roles).</param>
    /// <returns>The proposal.</returns>
    public static RuleOutcome SuggestForForeignKey(ForeignKeyInfo foreignKey, GuidedSessionState state)
    {
        var column = string.Join(string.Empty, foreignKey.FromColumns);
        var (name, nameReason) = NameFromColumn(column);
        var (characteristics, rule, characteristicReason) = foreignKey.IsSelfReference
            ? ([PropertyCharacteristic.Transitive], "R4", RuleReason.Of("relationship.chain"))
            : ((IReadOnlyList<PropertyCharacteristic>)[PropertyCharacteristic.Functional], "R3", RuleReason.Of("relationship.functional"));
        return new RuleOutcome(
            new DecisionValue(Relationship: new RelationshipValue(name, RelationshipDirection.Forward, characteristics, false, null)),
            $"R1-{rule}",
            [nameReason, characteristicReason, .. EnumerationNote(foreignKey.ToTable, state)]);
    }

    /// <summary>Proposes a many-to-many relationship for a link table (rule R5).</summary>
    /// <param name="table">The link table.</param>
    /// <param name="keys">Its two foreign keys in primary key order.</param>
    /// <param name="state">The guided state (target roles).</param>
    /// <returns>The proposal.</returns>
    public static RuleOutcome SuggestForLinkTable(TableInfo table, IReadOnlyList<ForeignKeyInfo> keys, GuidedSessionState state)
    {
        var range = keys[1].ToTable;
        var name = "has" + Pascal(NamingRules.Label(range));
        var reason = RuleReason.Of("relationship.linkTable", ("table", table.Name), ("from", keys[0].ToTable), ("to", range));
        return new RuleOutcome(
            new DecisionValue(Relationship: new RelationshipValue(name, RelationshipDirection.Forward, [], false, null)),
            "R5",
            [reason, .. EnumerationNote(range, state)]);
    }

    private static (string Name, RuleReason Reason) NameFromColumn(string column)
    {
        var suffix = IdentifierSuffixes.FirstOrDefault(candidate => column.Length > candidate.Length && column.EndsWith(candidate, StringComparison.Ordinal));
        if (suffix is null)
        {
            return (Camel(column), RuleReason.Of("relationship.nameKept", ("column", column)));
        }

        var stem = column[..^suffix.Length];
        return ("has" + Pascal(stem), RuleReason.Of("relationship.nameFromColumn", ("column", column), ("stem", stem)));
    }

    private static IReadOnlyList<RuleReason> EnumerationNote(string targetTable, GuidedSessionState state) =>
        state.RoleOf(targetTable) == TableRole.Enumeration
            ? [RuleReason.Of("relationship.enumerationTarget", ("target", targetTable))]
            : [];

    private static string Pascal(string text) =>
        string.Concat(NamingRules.SplitWords(text).Select(word => char.ToUpperInvariant(word[0]) + word[1..]));

    private static string Camel(string text)
    {
        var pascal = Pascal(text);
        return pascal.Length == 0 ? text : char.ToLowerInvariant(pascal[0]) + pascal[1..];
    }
}
