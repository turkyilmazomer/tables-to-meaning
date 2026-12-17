namespace TablesToMeaning.Domain.Interchange;

/// <summary>The ways one database can be described, from the raw tables to the ontology and the semantic layers of other tools.</summary>
public enum LayerKind
{
    /// <summary>The CREATE TABLE statements.</summary>
    Schema,

    /// <summary>The OWL ontology.</summary>
    Owl,

    /// <summary>The Apache Ossie semantic model.</summary>
    Ossie,

    /// <summary>What NVIDIA Auto Ontology keeps when it imports the Ossie model.</summary>
    Nvidia,

    /// <summary>The Wren AI manifest (MDL).</summary>
    Wren,
}

/// <summary>What kind of meaning an element carries.</summary>
public enum LayerElementKind
{
    /// <summary>A business concept.</summary>
    Concept,

    /// <summary>A list of allowed values.</summary>
    ValueList,

    /// <summary>A relationship from a foreign key.</summary>
    Relationship,

    /// <summary>A many-to-many relationship from a link table.</summary>
    ManyToMany,

    /// <summary>A transitive chain.</summary>
    Chain,

    /// <summary>A class defined by a value.</summary>
    ValueClass,

    /// <summary>A certified metric.</summary>
    Metric,
}

/// <summary>How much of an element a layer holds.</summary>
public enum LayerSupport
{
    /// <summary>The layer says the same thing.</summary>
    Kept,

    /// <summary>Part of it, or only as a text a tool may ignore.</summary>
    Partial,

    /// <summary>Nothing.</summary>
    Lost,
}

/// <summary>An element in one layer.</summary>
/// <param name="Support">How much of it the layer holds.</param>
/// <param name="Reason">Why, as a code the UI words (<c>layers.reason.*</c>).</param>
/// <param name="Anchor">The text of the line in the layer's file where the element starts, or null when it is not there.</param>
public sealed record LayerCell(LayerSupport Support, string Reason, string? Anchor);

/// <summary>An element of the ontology and what becomes of it in every layer.</summary>
/// <param name="Id">The ontology element.</param>
/// <param name="Kind">Kind.</param>
/// <param name="Label">Label.</param>
/// <param name="Source">Where it comes from in the database.</param>
/// <param name="Layers">One cell per layer.</param>
public sealed record LayerElement(string Id, LayerElementKind Kind, string Label, string Source, IReadOnlyDictionary<LayerKind, LayerCell> Layers);
