namespace TablesToMeaning.Domain.Ontology;

/// <summary>Where an object property comes from.</summary>
public enum ObjectPropertySource
{
    /// <summary>A foreign key column.</summary>
    ForeignKey,

    /// <summary>A link table between two other tables.</summary>
    LinkTable,

    /// <summary>The transitive chain property derived from a self-referencing relationship.</summary>
    Chain,
}
