using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Shapes;
using VDS.RDF;
using VDS.RDF.Shacl;

namespace TablesToMeaning.Infrastructure.Semantics;

/// <summary>
/// Validates with dotNetRdf.Shacl. The data graph is the asserted triples only: an inferred type from
/// <c>rdfs:range</c> would make a dangling reference look like a valid member of the target class and hide exactly the
/// finding the foreign key shape exists for. Results are traced back to constraints through the property shape IRI.
/// </summary>
internal sealed class ShaclValidator : IShaclValidator
{
    public Task<ValidationOutcome> ValidateAsync(
        ShapeModel shapes,
        OntologyModel ontology,
        IReadOnlyList<GraphTriple> asserted,
        IReadOnlyList<InferredTriple> inferred,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var data = new Graph();
        foreach (var triple in asserted)
        {
            INode value = triple.Value.IsIri
                ? data.CreateUriNode(UriFactory.Root.Create(triple.Value.Value))
                : data.CreateLiteralNode(triple.Value.Value, UriFactory.Root.Create(triple.Value.Datatype!));
            data.Assert(new Triple(data.CreateUriNode(UriFactory.Root.Create(triple.Subject)), data.CreateUriNode(UriFactory.Root.Create(triple.Predicate)), value));
        }

        var report = new ShapesGraph(ShaclWriter.BuildGraph(shapes)).Validate(data);
        var findings = report.Results
            .Select(result => (Shape: result.SourceShape as IUriNode, Focus: result.FocusNode, result.ResultValue))
            .Where(result => result.Shape is not null && result.Shape.Uri.OriginalString.StartsWith(shapes.Namespace, StringComparison.Ordinal))
            .Select(result => new ShapeFinding(
                result.Shape!.Uri.OriginalString[shapes.Namespace.Length..],
                NodeText(result.Focus) ?? string.Empty,
                NodeText(result.ResultValue)))
            .ToList();
        var reportGraph = report.Normalised;
        reportGraph.NamespaceMap.AddNamespace("sh", new Uri(ShaclWriter.Sh));
        return Task.FromResult(new ValidationOutcome(findings, TurtleText.Write(reportGraph)));
    }

    private static string? NodeText(INode? node) => node switch
    {
        IUriNode uri => uri.Uri.OriginalString,
        ILiteralNode literal => literal.Value,
        _ => null,
    };
}
