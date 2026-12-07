using TablesToMeaning.Application.Errors;
using TablesToMeaning.Application.Querying;
using TablesToMeaning.Domain.Metrics;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Querying;

namespace TablesToMeaning.Application.Agent;

/// <summary>What the agent sees of an ontology: the same facts the app's own prompts use, as structured data.</summary>
public static class AgentOntologyView
{
    /// <summary>The next call after <c>get_ontology</c>.</summary>
    public const string NextAfterOntology =
        "Pick the concepts the question is about, then call find_paths with the first one as from and the others as to. Use only these ids, columns and joins.";

    /// <summary>The next call after <c>find_paths</c>.</summary>
    public const string NextAfterPaths =
        "Write one SELECT that follows these joins (choose the path the question means when several are listed), put metric placeholders where metric values go, then call run_query.";

    /// <summary>Builds the ontology view.</summary>
    /// <param name="world">The world.</param>
    /// <returns>The view.</returns>
    public static AgentOntology Ontology(QueryWorld world)
    {
        var ontology = world.Ontology;
        var concepts = ontology.Classes.Select(ontClass => new AgentConcept(
            ontClass.Id,
            ontClass.Label,
            ontClass.Synonyms ?? [],
            string.IsNullOrWhiteSpace(ontClass.Description) ? null : ontClass.Description,
            ontClass.SourceTable,
            ontClass.Role == TableRole.Enumeration,
            [.. ontology.DataProperties.Where(property => property.DomainClassId == ontClass.Id)
                .Select(property => new AgentField(property.Id, property.Label, SqlIdentifier.Reference(property.SourceTable, property.SourceColumn), property.Range.ToString()))])).ToList();
        var relationships = ontology.ObjectProperties.Where(property => property.Source != ObjectPropertySource.Chain).Select(property => new AgentRelationship(
            property.Id,
            property.Label,
            property.DomainClassId,
            property.RangeClassId,
            QueryPromptBuilder.JoinText(world, property),
            property.Characteristics.Contains(PropertyCharacteristic.Functional),
            IsTransitive(world, property),
            property.InverseName)).ToList();
        var metrics = ontology.Metrics.Select(metric => (Metric: metric, Macro: world.MacroMetrics.FirstOrDefault(macro => macro.Id == world.MacroIdOf(metric.Id))))
            .Where(pair => pair.Macro is not null)
            .Select(pair => new AgentMetric(pair.Metric.Id, pair.Metric.Label, pair.Metric.Description, pair.Macro!.Grain, pair.Metric.Format.ToString(), MetricMacros.Macro(pair.Macro.Id), pair.Macro.Expression))
            .ToList();
        var notes = world.QualityNotes.Select(note => new AgentNote(note.TargetId, note.Explanation)).ToList();
        return new AgentOntology(concepts, relationships, metrics, notes, NextAfterOntology);
    }

    /// <summary>The shortest paths from one concept to others, with the joins of every step.</summary>
    /// <param name="world">The world.</param>
    /// <param name="from">The start concept.</param>
    /// <param name="targets">The other concepts.</param>
    /// <returns>The paths.</returns>
    public static AgentPaths Paths(QueryWorld world, string from, IReadOnlyList<string> targets)
    {
        if (targets.Prepend(from).FirstOrDefault(id => world.Class(id) is null) is { } unknown)
        {
            throw new AgentToolException(UserError.Of("agent.unknownElement", ("id", unknown)));
        }

        var planned = PathPlanner.Plan(world.Ontology, [from, .. targets]);
        var byTarget = planned.ToDictionary(path => path.ToClassId, StringComparer.Ordinal);
        var result = targets.Distinct(StringComparer.Ordinal).Where(target => target != from).Select(target =>
        {
            var path = byTarget[target];
            return new AgentPath(target, path.Count > 0, path.Count, path.Count > 1, [.. Alternatives(path).Select(steps => (IReadOnlyList<AgentPathStep>)[.. steps.Select(step => Step(world, step))])]);
        }).ToList();
        return new AgentPaths(from, result, NextAfterPaths);
    }

    private static IReadOnlyList<IReadOnlyList<PathStep>> Alternatives(QueryPath path)
    {
        if (path.Alternatives is { Count: > 1 } listed)
        {
            return listed;
        }

        return path.Count == 0 ? [] : [path.Steps];
    }

    private static AgentPathStep Step(QueryWorld world, PathStep step)
    {
        var property = world.Ontology.ObjectProperties.First(candidate => candidate.Id == step.PropertyId);
        return new AgentPathStep(step.PropertyId, step.FromClassId, step.ToClassId, !step.Forward, QueryPromptBuilder.JoinText(world, property));
    }

    private static bool IsTransitive(QueryWorld world, OntObjectProperty property) =>
        property.Characteristics.Contains(PropertyCharacteristic.Transitive)
        || (property.SuperPropertyIds ?? []).Any(id => world.Ontology.ObjectProperties.Any(chain => chain.Id == id && chain.Source == ObjectPropertySource.Chain));
}
