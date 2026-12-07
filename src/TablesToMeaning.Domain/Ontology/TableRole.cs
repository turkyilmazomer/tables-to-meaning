namespace TablesToMeaning.Domain.Ontology;

/// <summary>What a table represents in the ontology.</summary>
public enum TableRole
{
    /// <summary>A business concept (an OWL class).</summary>
    Concept,

    /// <summary>A many-to-many relationship between two other tables (no class of its own).</summary>
    LinkTable,

    /// <summary>A short list of allowed values (a SKOS concept scheme).</summary>
    Enumeration,
}
