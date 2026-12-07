namespace TablesToMeaning.Domain.Ontology;

/// <summary>A data (literal-valued) property.</summary>
/// <param name="Id">Local name relative to the ontology base IRI.</param>
/// <param name="Label">Human-readable label.</param>
/// <param name="DomainClassId">The class the property belongs to.</param>
/// <param name="SourceTable">Source table.</param>
/// <param name="SourceColumn">Source column.</param>
/// <param name="Range">Value datatype.</param>
/// <param name="Provenance">How the property was obtained.</param>
public sealed record OntDataProperty(
    string Id,
    string Label,
    string DomainClassId,
    string SourceTable,
    string SourceColumn,
    XsdDatatype Range,
    Provenance Provenance);
