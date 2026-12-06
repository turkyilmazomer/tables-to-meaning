using OntologyPlayground.Domain.Ontology;

namespace OntologyPlayground.Domain.Querying;

/// <summary>One relationship on a path, in the direction the path walks it.</summary>
/// <param name="PropertyId">The object property.</param>
/// <param name="FromClassId">The class the step starts at.</param>
/// <param name="ToClassId">The class the step ends at.</param>
/// <param name="Forward">The step follows the property from its domain to its range.</param>
public sealed record PathStep(string PropertyId, string FromClassId, string ToClassId, bool Forward);

/// <summary>A shortest path between two classes in the ontology graph.</summary>
/// <param name="FromClassId">Start.</param>
/// <param name="ToClassId">End.</param>
/// <param name="Steps">Relationships to follow (empty when <see cref="Count"/> is 0).</param>
/// <param name="Count">How many shortest paths exist: 0 unreachable, 1 unambiguous, more when the question is ambiguous.</param>
public sealed record QueryPath(string FromClassId, string ToClassId, IReadOnlyList<PathStep> Steps, int Count);

/// <summary>
/// Plans how the classes a question mentions are connected: shortest paths in the ontology graph, from the first class
/// to each of the others. Relationships from foreign keys and link tables are edges in both directions; derived chain
/// properties are not (they are the same relationship). Deterministic: ties are broken by property id, and the number
/// of shortest paths is reported so ambiguity is visible.
/// </summary>
public static class PathPlanner
{
    /// <summary>Plans the paths.</summary>
    /// <param name="ontology">The ontology.</param>
    /// <param name="classIds">Classes the question mentions; the first is where every path starts (for example a metric's grain).</param>
    /// <returns>One path per other class, in the given order.</returns>
    public static IReadOnlyList<QueryPath> Plan(OntologyModel ontology, IReadOnlyList<string> classIds)
    {
        var distinct = classIds.Distinct(StringComparer.Ordinal).ToList();
        if (distinct.Count < 2)
        {
            return [];
        }

        var edges = Edges(ontology);
        var search = Search(edges, distinct[0]);
        return [.. distinct.Skip(1).Select(target => search.TryGetValue(target, out var node)
            ? new QueryPath(distinct[0], target, PathTo(search, target), node.Paths)
            : new QueryPath(distinct[0], target, [], 0))];
    }

    private static Dictionary<string, List<PathStep>> Edges(OntologyModel ontology)
    {
        var classes = ontology.Classes.Select(ontClass => ontClass.Id).ToHashSet(StringComparer.Ordinal);
        var edges = new Dictionary<string, List<PathStep>>(StringComparer.Ordinal);
        foreach (var property in ontology.ObjectProperties
                     .Where(property => property.Source != ObjectPropertySource.Chain && classes.Contains(property.DomainClassId) && classes.Contains(property.RangeClassId))
                     .OrderBy(property => property.Id, StringComparer.Ordinal))
        {
            Add(edges, new PathStep(property.Id, property.DomainClassId, property.RangeClassId, true));
            if (property.DomainClassId != property.RangeClassId)
            {
                Add(edges, new PathStep(property.Id, property.RangeClassId, property.DomainClassId, false));
            }
        }

        return edges;
    }

    private static void Add(Dictionary<string, List<PathStep>> edges, PathStep step)
    {
        if (!edges.TryGetValue(step.FromClassId, out var list))
        {
            edges[step.FromClassId] = list = [];
        }

        list.Add(step);
    }

    /// <summary>Breadth-first search counting shortest paths and remembering the first step that reached each class.</summary>
    private static Dictionary<string, Node> Search(Dictionary<string, List<PathStep>> edges, string start)
    {
        var nodes = new Dictionary<string, Node>(StringComparer.Ordinal) { [start] = new Node(0, 1, null) };
        var queue = new Queue<string>([start]);
        while (queue.TryDequeue(out var current))
        {
            var node = nodes[current];
            foreach (var step in edges.GetValueOrDefault(current) ?? [])
            {
                if (!nodes.TryGetValue(step.ToClassId, out var next))
                {
                    nodes[step.ToClassId] = new Node(node.Distance + 1, node.Paths, step);
                    queue.Enqueue(step.ToClassId);
                }
                else if (next.Distance == node.Distance + 1)
                {
                    nodes[step.ToClassId] = next with { Paths = next.Paths + node.Paths };
                }
            }
        }

        return nodes;
    }

    private static List<PathStep> PathTo(Dictionary<string, Node> nodes, string target)
    {
        var path = new List<PathStep>();
        var current = nodes[target];
        while (current.Via is { } step)
        {
            path.Insert(0, step);
            current = nodes[step.FromClassId];
        }

        return path;
    }

    private sealed record Node(int Distance, int Paths, PathStep? Via);
}
