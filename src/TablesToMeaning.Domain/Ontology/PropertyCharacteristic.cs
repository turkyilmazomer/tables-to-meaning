namespace TablesToMeaning.Domain.Ontology;

/// <summary>OWL characteristics of an object property.</summary>
public enum PropertyCharacteristic
{
    /// <summary>owl:TransitiveProperty.</summary>
    Transitive,

    /// <summary>owl:SymmetricProperty.</summary>
    Symmetric,

    /// <summary>owl:FunctionalProperty.</summary>
    Functional,

    /// <summary>owl:InverseFunctionalProperty.</summary>
    InverseFunctional,
}
