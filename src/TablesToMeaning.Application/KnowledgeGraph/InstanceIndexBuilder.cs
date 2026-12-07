using System.Globalization;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Mapping;
using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Application.KnowledgeGraph;

/// <summary>
/// Builds the Instances view: for every concept class, its first individuals (ordered by key, numbers numerically) and
/// the relationships among them, asserted and inferred. Labels come from name columns (first and last name together
/// when both exist), otherwise the key.
/// </summary>
public static class InstanceIndexBuilder
{
    /// <summary>Most individuals shown per class.</summary>
    public const int MaxNodes = 150;

    /// <summary>Builds the index.</summary>
    /// <param name="ontology">The ontology.</param>
    /// <param name="asserted">Asserted triples.</param>
    /// <param name="inferred">Inferred triples.</param>
    /// <returns>The index.</returns>
    public static InstanceIndex Build(OntologyModel ontology, IReadOnlyList<GraphTriple> asserted, IReadOnlyList<InferredTriple> inferred)
    {
        var dataNamespace = DataIris.DataNamespace(ontology.BaseIri);
        var properties = PropertyLabels(ontology);
        var typed = asserted
            .Where(triple => triple.Predicate == RdfVocabulary.Type && triple.Value.IsIri)
            .GroupBy(triple => triple.Value.Value, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(triple => triple.Subject).ToList(), StringComparer.Ordinal);
        var edges = asserted
            .Where(triple => triple.Value.IsIri && properties.ContainsKey(triple.Predicate))
            .Select(triple => (Triple: triple, Inferred: false, RuleId: (string?)null))
            .Concat(inferred.Where(item => item.Triple.Value.IsIri && properties.ContainsKey(item.Triple.Predicate)).Select(item => (item.Triple, Inferred: true, RuleId: (string?)item.RuleId)))
            .ToList();
        var classes = new List<InstanceGraph>();
        foreach (var ontClass in ontology.Classes.Where(ontClass => ontClass.Role == TableRole.Concept).OrderBy(ontClass => ontClass.Id, StringComparer.Ordinal))
        {
            if (!typed.TryGetValue(ontology.BaseIri + ontClass.Id, out var members))
            {
                continue;
            }

            var labels = Labels(ontology, ontClass, asserted);
            var nodes = members
                .Select(iri => (Iri: iri, Key: QualityReportBuilder.KeyOf(dataNamespace, ontClass.Id, iri)))
                .OrderBy(node => node.Key, KeyComparer.Instance)
                .Take(MaxNodes)
                .Select(node => new InstanceNode(node.Iri, node.Key, labels.GetValueOrDefault(node.Iri, node.Key)))
                .ToList();
            var shown = nodes.Select(node => node.Iri).ToHashSet(StringComparer.Ordinal);
            var classEdges = edges
                .Where(edge => shown.Contains(edge.Triple.Subject) && shown.Contains(edge.Triple.Value.Value))
                .Select(edge => new InstanceEdge(
                    edge.Triple.Id,
                    edge.Triple.Subject,
                    edge.Triple.Value.Value,
                    properties[edge.Triple.Predicate].Id,
                    properties[edge.Triple.Predicate].Label,
                    edge.Inferred,
                    edge.RuleId))
                .ToList();
            classes.Add(new InstanceGraph(ontClass.Id, members.Count, nodes, classEdges));
        }

        return new InstanceIndex(classes);
    }

    /// <summary>Object properties, their inverses and chains, by IRI.</summary>
    private static Dictionary<string, (string Id, string Label)> PropertyLabels(OntologyModel ontology)
    {
        var labels = new Dictionary<string, (string Id, string Label)>(StringComparer.Ordinal);
        foreach (var property in ontology.ObjectProperties)
        {
            labels[ontology.BaseIri + property.Id] = (property.Id, property.Label);
            if (property.InverseId is { } inverse)
            {
                labels[ontology.BaseIri + inverse] = (inverse, property.InverseName ?? inverse);
            }
        }

        return labels;
    }

    private static Dictionary<string, string> Labels(OntologyModel ontology, OntClass ontClass, IReadOnlyList<GraphTriple> asserted)
    {
        var columns = ontology.DataProperties.Where(property => property.DomainClassId == ontClass.Id).ToList();
        var first = columns.FirstOrDefault(property => Is(property, "firstname"));
        var last = columns.FirstOrDefault(property => Is(property, "lastname"));
        var parts = first is not null && last is not null
            ? [first, last]
            : columns.Where(property => property.SourceColumn.Contains("name", StringComparison.OrdinalIgnoreCase) || Is(property, "title")).Take(1).ToList();
        if (parts.Count == 0)
        {
            return [];
        }

        var predicates = parts.Select(part => ontology.BaseIri + part.Id).ToList();
        return asserted
            .Where(triple => predicates.Contains(triple.Predicate))
            .GroupBy(triple => triple.Subject, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => string.Join(' ', predicates.Select(predicate => group.FirstOrDefault(triple => triple.Predicate == predicate)?.Value.Value).OfType<string>()),
                StringComparer.Ordinal);
    }

    private static bool Is(OntDataProperty property, string normalized) =>
        string.Equals(property.SourceColumn.Replace("_", string.Empty, StringComparison.Ordinal), normalized, StringComparison.OrdinalIgnoreCase);

    /// <summary>Orders keys numerically when both are numbers, otherwise ordinally.</summary>
    private sealed class KeyComparer : IComparer<string>
    {
        public static readonly KeyComparer Instance = new();

        public int Compare(string? x, string? y)
        {
            if (long.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out var left)
                && long.TryParse(y, NumberStyles.Integer, CultureInfo.InvariantCulture, out var right))
            {
                return left.CompareTo(right);
            }

            return string.CompareOrdinal(x, y);
        }
    }
}
