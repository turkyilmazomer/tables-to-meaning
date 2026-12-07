using System.Globalization;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Metrics;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Application.KnowledgeGraph;

/// <summary>Reads the values of the enumerations that relationships asked to define value classes for.</summary>
public static class EnumerationMemberReader
{
    /// <summary>Enumerations with more values than this do not get value classes.</summary>
    public const int MaxValues = 6;

    /// <summary>Reads the members, through the SQL guard.</summary>
    /// <param name="guard">The SQL guard.</param>
    /// <param name="databasePath">The session database.</param>
    /// <param name="schema">The schema.</param>
    /// <param name="state">The guided state.</param>
    /// <param name="timeout">Query timeout.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Members by enumeration table; empty when no relationship asks for value classes.</returns>
    public static async Task<IReadOnlyDictionary<string, IReadOnlyList<EnumerationMember>>> ReadAsync(
        ISqlGuardedExecutor guard,
        string databasePath,
        SchemaModel schema,
        GuidedSessionState state,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var members = new Dictionary<string, IReadOnlyList<EnumerationMember>>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in TablesWithValueClasses(schema, state))
        {
            if (await ReadTableAsync(guard, databasePath, table, timeout, cancellationToken) is { } values)
            {
                members[table.Name] = values;
            }
        }

        return members;
    }

    private static List<TableInfo> TablesWithValueClasses(SchemaModel schema, GuidedSessionState state) =>
        [.. schema.ForeignKeys
            .Where(foreignKey => state.Find(GuidedStepKind.DefineRelationships, GuidedItemCatalog.ForeignKeyTarget(foreignKey))?.Value.Relationship?.DefineValueClasses == true
                && state.RoleOf(foreignKey.ToTable) == TableRole.Enumeration)
            .Select(foreignKey => schema.FindTable(foreignKey.ToTable))
            .OfType<TableInfo>()
            .DistinctBy(table => table.Name, StringComparer.OrdinalIgnoreCase)];

    private static async Task<IReadOnlyList<EnumerationMember>?> ReadTableAsync(ISqlGuardedExecutor guard, string databasePath, TableInfo table, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var primaryKey = table.GetPrimaryKey();
        if (primaryKey.Count != 1)
        {
            return null;
        }

        var key = primaryKey[0].Name;
        var label = table.Columns.FirstOrDefault(column => !column.IsPrimaryKey && SqlTypeMapper.ToXsd(column.DeclaredType) == XsdDatatype.XsdString)?.Name ?? key;
        var sql = $"SELECT {SqlIdentifier.Quote(key)}, {SqlIdentifier.Quote(label)} FROM {SqlIdentifier.Quote(table.Name)} ORDER BY {SqlIdentifier.Quote(key)} LIMIT {MaxValues + 1}";
        var result = await guard.ExecuteAsync(databasePath, sql, new GuardPolicy([table.Name], timeout, MaxValues + 1), cancellationToken);
        return result.Succeeded && result.Rows.Count <= MaxValues
            ? [.. result.Rows.Select(row => new EnumerationMember(Text(row[0]), Text(row[1])))]
            : null;
    }

    private static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
}
