using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Domain.Querying;

/// <summary>One relationship on a path, in the direction the path walks it.</summary>
/// <param name="PropertyId">The object property.</param>
/// <param name="FromClassId">The class the step starts at.</param>
/// <param name="ToClassId">The class the step ends at.</param>
/// <param name="Forward">The step follows the property from its domain to its range.</param>
public sealed record PathStep(string PropertyId, string FromClassId, string ToClassId, bool Forward);

/// <summary>A shortest path between two classes in the ontology graph.</summary>
/// <param name="FromClassId">Start.</param>
/// <param name="ToClassId">End.</param>
/// <param name="Steps">
/// Relationships to follow (empty when <see cref="Count"/> is 0). With several shortest paths: the one the query used once
/// that is known (<see cref="Resolved"/>), otherwise the first.
/// </param>
/// <param name="Count">How many shortest paths exist: 0 unreachable, 1 unambiguous, more when the question is ambiguous.</param>
/// <param name="Alternatives">
/// When <see cref="Count"/> is more than 1: the shortest paths, at most <see cref="PathPlanner.MaxListedPaths"/>, in a
/// fixed order (<see cref="Steps"/> is one of them); otherwise null.
/// </param>
/// <param name="Resolved">The query's tables showed which of the alternatives it used.</param>
public sealed record QueryPath(
    string FromClassId,
    string ToClassId,
    IReadOnlyList<PathStep> Steps,
    int Count,
    IReadOnlyList<IReadOnlyList<PathStep>>? Alternatives = null,
    bool Resolved = false)
{
    /// <summary>The paths a reader should consider: the one used when known, otherwise every listed alternative.</summary>
    /// <returns>The paths (a method, not a property, so it is not serialized with the trace).</returns>
    public IEnumerable<IReadOnlyList<PathStep>> CandidatePaths() =>
        Resolved || Alternatives is not { Count: > 0 } alternatives ? [Steps] : alternatives;
}

/// <summary>
/// Plans how the classes a question mentions are connected: shortest paths in the ontology graph, from the first class
/// to each of the others. Relationships from foreign keys and link tables are edges in both directions; derived chain
/// properties are not (they are the same relationship). Deterministic: paths are listed in property id order, and the
/// number of shortest paths is reported so ambiguity is visible. Equally short paths are all listed (up to
/// <see cref="MaxListedPaths"/>), so the prompt can offer each with its joins and the trace can show which one the query
/// used.
/// </summary>
public static class PathPlanner
{
    /// <summary>Most equally short paths listed for one pair of classes.</summary>
    public const int MaxListedPaths = 4;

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

        var search = Search(Edges(ontology), distinct[0]);
        return [.. distinct.Skip(1).Select(target => PathTo(search, distinct[0], target))];
    }

    /// <summary>
    /// Marks which of each ambiguous path's alternatives a query used: of the alternatives whose tables (its classes'
    /// tables and link tables) the query all reads, the one no other such alternative contains more tables than, when
    /// exactly one is left (a query that reads a link table used the path through it, not a shorter-tabled twin).
    /// Other paths are returned unchanged.
    /// </summary>
    /// <param name="paths">The planned paths.</param>
    /// <param name="ontology">The ontology.</param>
    /// <param name="tablesRead">Tables the query reads, compared case-insensitively.</param>
    /// <returns>The paths, resolved where possible.</returns>
    public static IReadOnlyList<QueryPath> Resolve(IReadOnlyList<QueryPath> paths, OntologyModel ontology, IReadOnlyCollection<string> tablesRead)
    {
        var read = tablesRead.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. paths.Select(path =>
        {
            if (path.Alternatives is not { Count: > 1 } alternatives)
            {
                return path;
            }

            var qualifying = alternatives
                .Select(alternative => (Steps: alternative, Tables: Tables(ontology, alternative).ToHashSet(StringComparer.OrdinalIgnoreCase)))
                .Where(candidate => candidate.Tables.All(read.Contains))
                .ToList();
            var used = qualifying.Where(candidate => !qualifying.Any(other => candidate.Tables.IsProperSubsetOf(other.Tables))).ToList();
            return used.Count == 1 ? path with { Steps = used[0].Steps, Resolved = true } : path with { Steps = alternatives[0], Resolved = false };
        })];
    }

    /// <summary>The tables a path reads: each class's table and the link table of each link-table relationship.</summary>
    /// <param name="ontology">The ontology.</param>
    /// <param name="steps">The path.</param>
    /// <returns>Table names.</returns>
    public static IEnumerable<string> Tables(OntologyModel ontology, IReadOnlyList<PathStep> steps)
    {
        var classes = ontology.Classes.ToDictionary(ontClass => ontClass.Id, ontClass => ontClass.SourceTable, StringComparer.Ordinal);
        var linkTables = ontology.ObjectProperties.Where(property => property.Source == ObjectPropertySource.LinkTable)
            .ToDictionary(property => property.Id, property => property.SourceForeignKeyId, StringComparer.Ordinal);
        return steps.SelectMany(step => new[] { step.FromClassId, step.ToClassId }).Select(id => classes.GetValueOrDefault(id)).OfType<string>()
            .Concat(steps.Select(step => linkTables.GetValueOrDefault(step.PropertyId)).OfType<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static QueryPath PathTo(Dictionary<string, Node> search, string start, string target)
    {
        if (!search.TryGetValue(target, out var node))
        {
            return new QueryPath(start, target, [], 0);
        }

        var listed = Enumerate(search, target).Take(MaxListedPaths).ToList();
        return node.Paths > 1
            ? new QueryPath(start, target, listed[0], node.Paths, listed)
            : new QueryPath(start, target, listed[0], node.Paths);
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

    /// <summary>Breadth-first search counting shortest paths and remembering every step that reaches a class on one.</summary>
    private static Dictionary<string, Node> Search(Dictionary<string, List<PathStep>> edges, string start)
    {
        var nodes = new Dictionary<string, Node>(StringComparer.Ordinal) { [start] = new Node(0, 1, []) };
        var queue = new Queue<string>([start]);
        while (queue.TryDequeue(out var current))
        {
            var node = nodes[current];
            foreach (var step in edges.GetValueOrDefault(current) ?? [])
            {
                if (!nodes.TryGetValue(step.ToClassId, out var next))
                {
                    nodes[step.ToClassId] = new Node(node.Distance + 1, node.Paths, [step]);
                    queue.Enqueue(step.ToClassId);
                }
                else if (next.Distance == node.Distance + 1)
                {
                    next.Via.Add(step);
                    nodes[step.ToClassId] = next with { Paths = next.Paths + node.Paths };
                }
            }
        }

        return nodes;
    }

    /// <summary>Every shortest path to a class, lazily, in the order the search met the steps.</summary>
    private static IEnumerable<IReadOnlyList<PathStep>> Enumerate(Dictionary<string, Node> nodes, string target)
    {
        var node = nodes[target];
        if (node.Via.Count == 0)
        {
            yield return [];
            yield break;
        }

        foreach (var step in node.Via)
        {
            foreach (var prefix in Enumerate(nodes, step.FromClassId))
            {
                yield return [.. prefix, step];
            }
        }
    }

    private sealed record Node(int Distance, int Paths, List<PathStep> Via);
}
