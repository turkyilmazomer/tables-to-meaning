namespace TablesToMeaning.Domain.Ontology;

/// <summary>An ontology: classes, properties and metrics under a base IRI.</summary>
/// <param name="BaseIri">Namespace IRI that element local names are relative to (ends with <c>/</c> or <c>#</c>).</param>
/// <param name="Classes">Classes.</param>
/// <param name="ObjectProperties">Object properties.</param>
/// <param name="DataProperties">Data properties.</param>
/// <param name="Metrics">Metric definitions.</param>
/// <param name="ValueClasses">Classes defined by an enumeration value (<c>owl:hasValue</c>).</param>
public sealed record OntologyModel(
    string BaseIri,
    IReadOnlyList<OntClass> Classes,
    IReadOnlyList<OntObjectProperty> ObjectProperties,
    IReadOnlyList<OntDataProperty> DataProperties,
    IReadOnlyList<OntMetric> Metrics,
    IReadOnlyList<OntValueClass>? ValueClasses = null);
