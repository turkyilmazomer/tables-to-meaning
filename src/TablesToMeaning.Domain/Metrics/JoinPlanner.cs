using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Metrics;

/// <summary>
/// Finds the joins a metric needs: from the grain table, follow many-to-one relationships (foreign keys between tables
/// that are not link tables, as defined in step 3) to every other table the expression uses. Each table must be
/// reachable by exactly one shortest path; two paths of the same length make the expression ambiguous.
/// </summary>
public static class JoinPlanner
{
    /// <summary>Plans the joins.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="state">The guided state (table roles).</param>
    /// <param name="grain">The grain table.</param>
    /// <param name="tables">Tables the expression uses.</param>
    /// <returns>Foreign keys to join, in join order, or an error message.</returns>
    public static (IReadOnlyList<ForeignKeyInfo> Joins, string? Error) Plan(SchemaModel schema, GuidedSessionState state, string grain, IEnumerable<string> tables)
    {
        var edges = schema.ForeignKeys
            .Where(foreignKey => !foreignKey.IsSelfReference
                && state.RoleOf(foreignKey.FromTable) != TableRole.LinkTable
                && state.RoleOf(foreignKey.ToTable) != TableRole.LinkTable)
            .OrderBy(foreignKey => foreignKey.Id, StringComparer.Ordinal)
            .ToList();
        var search = Search(edges, grain);
        var joins = new List<ForeignKeyInfo>();
        foreach (var table in tables.Where(table => !Same(table, grain)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!search.TryGetValue(table, out var node))
            {
                return ([], $"{table} cannot be reached from {grain} through many-to-one relationships.");
            }

            if (node.Paths > 1)
            {
                return ([], $"{table} can be reached from {grain} in more than one way; the expression is ambiguous.");
            }

            foreach (var step in PathTo(search, table).Where(step => !joins.Contains(step)))
            {
                joins.Add(step);
            }
        }

        var joinedTwice = joins.GroupBy(join => join.ToTable, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1);
        return joinedTwice is null
            ? (joins, null)
            : ([], $"{joinedTwice.Key} would be joined twice; the expression is ambiguous.");
    }

    /// <summary>Breadth-first search counting shortest paths and remembering how each table was first reached.</summary>
    private static Dictionary<string, Node> Search(List<ForeignKeyInfo> edges, string grain)
    {
        var nodes = new Dictionary<string, Node>(StringComparer.OrdinalIgnoreCase) { [grain] = new Node(0, 1, null) };
        var queue = new Queue<string>([grain]);
        while (queue.TryDequeue(out var table))
        {
            var current = nodes[table];
            foreach (var edge in edges.Where(edge => Same(edge.FromTable, table)))
            {
                if (!nodes.TryGetValue(edge.ToTable, out var next))
                {
                    nodes[edge.ToTable] = new Node(current.Distance + 1, current.Paths, edge);
                    queue.Enqueue(edge.ToTable);
                }
                else if (next.Distance == current.Distance + 1)
                {
                    nodes[edge.ToTable] = next with { Paths = next.Paths + current.Paths };
                }
            }
        }

        return nodes;
    }

    private static List<ForeignKeyInfo> PathTo(Dictionary<string, Node> nodes, string table)
    {
        var path = new List<ForeignKeyInfo>();
        var current = nodes[table];
        while (current.Via is { } edge)
        {
            path.Insert(0, edge);
            current = nodes[edge.FromTable];
        }

        return path;
    }

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private sealed record Node(int Distance, int Paths, ForeignKeyInfo? Via);
}
