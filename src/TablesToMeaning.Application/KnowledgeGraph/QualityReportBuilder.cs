using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Mapping;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Shapes;

namespace TablesToMeaning.Application.KnowledgeGraph;

/// <summary>Groups SHACL findings by constraint and traces each focus node back to its table row.</summary>
public static class QualityReportBuilder
{
    /// <summary>Related rows kept per constraint.</summary>
    public const int MaxRowsPerGroup = 100;

    /// <summary>Builds the report.</summary>
    /// <param name="shapes">The shapes.</param>
    /// <param name="ontology">The ontology.</param>
    /// <param name="findings">The SHACL findings.</param>
    /// <param name="partialGraph">Whether the graph was cut at the triple limit.</param>
    /// <returns>The report.</returns>
    public static QualityReport Build(ShapeModel shapes, OntologyModel ontology, IReadOnlyList<ShapeFinding> findings, bool partialGraph)
    {
        var dataNamespace = DataIris.DataNamespace(ontology.BaseIri);
        var groups = new List<QualityGroup>();
        foreach (var byConstraint in findings.GroupBy(finding => finding.ConstraintId, StringComparer.Ordinal))
        {
            var (shape, constraint) = shapes.Find(byConstraint.Key);
            if (shape is null || constraint is null)
            {
                continue;
            }

            var rows = byConstraint
                .Select(finding => new QualityRow(KeyOf(dataNamespace, shape.ClassId, finding.FocusNode), finding.Value))
                .DistinctBy(row => (row.Key, row.Value))
                .OrderBy(row => row.Key, StringComparer.Ordinal)
                .ToList();
            groups.Add(new QualityGroup(
                constraint.Id,
                constraint.Severity,
                constraint.Source,
                constraint.InferredFromData,
                shape.ClassId,
                ontology.Classes.FirstOrDefault(ontClass => ontClass.Id == shape.ClassId)?.Label ?? shape.ClassId,
                shape.SourceTable,
                constraint.SourceColumn,
                constraint.PathIri.StartsWith(ontology.BaseIri, StringComparison.Ordinal) ? constraint.PathIri[ontology.BaseIri.Length..] : constraint.PathIri,
                constraint.FilledShare,
                rows.Count,
                [.. rows.Take(MaxRowsPerGroup)]));
        }

        return new QualityReport(
            shapes.NodeShapes.Count,
            shapes.NodeShapes.Sum(shape => shape.Constraints.Count),
            [.. groups.OrderBy(group => group.Severity).ThenBy(group => group.Table, StringComparer.Ordinal).ThenBy(group => group.Column, StringComparer.Ordinal)],
            partialGraph);
    }

    /// <summary>The key part of an individual's IRI (decoded), or the IRI when it is not one of ours.</summary>
    /// <param name="dataNamespace">The data namespace.</param>
    /// <param name="classId">The class local name.</param>
    /// <param name="iri">The IRI.</param>
    /// <returns>The key.</returns>
    public static string KeyOf(string dataNamespace, string classId, string iri)
    {
        var prefix = $"{dataNamespace}{classId}/";
        return iri.StartsWith(prefix, StringComparison.Ordinal) ? Uri.UnescapeDataString(iri[prefix.Length..]) : iri;
    }
}
