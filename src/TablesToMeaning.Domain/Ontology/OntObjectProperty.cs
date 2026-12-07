namespace TablesToMeaning.Domain.Ontology;

/// <summary>An object property (a relationship between two classes).</summary>
/// <param name="Id">Local name relative to the ontology base IRI.</param>
/// <param name="Label">Human-readable label.</param>
/// <param name="DomainClassId">Class of the subject.</param>
/// <param name="RangeClassId">Class of the object.</param>
/// <param name="SourceForeignKeyId">The foreign key (or link table) the relationship was mapped from.</param>
/// <param name="Characteristics">OWL characteristics.</param>
/// <param name="Provenance">How the property was obtained.</param>
/// <param name="Source">Foreign key, link table or derived chain.</param>
/// <param name="InverseId">Local name of the inverse property, if one was named.</param>
/// <param name="InverseName">Label of the inverse property.</param>
/// <param name="SuperPropertyIds">Properties this one is a sub-property of.</param>
public sealed record OntObjectProperty(
    string Id,
    string Label,
    string DomainClassId,
    string RangeClassId,
    string SourceForeignKeyId,
    IReadOnlyList<PropertyCharacteristic> Characteristics,
    Provenance Provenance,
    ObjectPropertySource Source = ObjectPropertySource.ForeignKey,
    string? InverseId = null,
    string? InverseName = null,
    IReadOnlyList<string>? SuperPropertyIds = null);
