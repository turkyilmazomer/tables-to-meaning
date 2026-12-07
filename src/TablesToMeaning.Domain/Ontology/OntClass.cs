namespace TablesToMeaning.Domain.Ontology;

/// <summary>An ontology class (a business concept) or, for enumerations, a concept scheme.</summary>
/// <param name="Id">Local name relative to the ontology base IRI (stable: derived from the table name).</param>
/// <param name="Label">Human-readable label.</param>
/// <param name="SourceTable">The table the class was mapped from.</param>
/// <param name="Provenance">How the class was obtained.</param>
/// <param name="Role">Concept or enumeration.</param>
/// <param name="Description">Optional one-sentence description.</param>
/// <param name="Synonyms">Other words people use for the concept.</param>
public sealed record OntClass(
    string Id,
    string Label,
    string SourceTable,
    Provenance Provenance,
    TableRole Role = TableRole.Concept,
    string? Description = null,
    IReadOnlyList<string>? Synonyms = null);
