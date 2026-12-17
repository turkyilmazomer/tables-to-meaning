using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Interchange;

/// <summary>The sentences the exports carry for what a semantic layer has no field for.</summary>
internal static class LayerTexts
{
    /// <summary>How a join reads, and that a chain must be followed by the query.</summary>
    /// <param name="foreignKey">The foreign key.</param>
    /// <param name="ontology">The ontology.</param>
    /// <param name="names">Layer names.</param>
    /// <returns>The sentence, for example <c>Flight Leg flownBy Aircraft.</c></returns>
    public static string Join(ForeignKeyInfo foreignKey, OntologyModel ontology, LayerNames names)
    {
        if (LayerNames.PropertyOf(foreignKey, ontology) is not { } property)
        {
            return $"{names.Of(foreignKey.FromTable)} references {names.Of(foreignKey.ToTable)}.";
        }

        var chain = property.SuperPropertyIds is { Count: > 0 }
            ? " This is the direct link only; follow it repeatedly with a recursive query for the whole chain."
            : string.Empty;
        return $"{Reading(property, ontology)}.{chain}";
    }

    /// <summary>What a link table means.</summary>
    /// <param name="table">The table.</param>
    /// <param name="ontology">The ontology.</param>
    /// <returns>The sentence, or null when the table is not a link table.</returns>
    public static string? Link(string table, OntologyModel ontology) =>
        ontology.ObjectProperties.FirstOrDefault(property => property.Source == ObjectPropertySource.LinkTable && string.Equals(property.SourceForeignKeyId, table, StringComparison.OrdinalIgnoreCase)) is { } link
            ? $"Link table: {Reading(link, ontology)} (many to many)."
            : null;

    private static string Reading(OntObjectProperty property, OntologyModel ontology)
    {
        string LabelOf(string classId) => ontology.Classes.First(candidate => candidate.Id == classId).Label;
        return $"{LabelOf(property.DomainClassId)} {property.Label} {LabelOf(property.RangeClassId)}";
    }
}
