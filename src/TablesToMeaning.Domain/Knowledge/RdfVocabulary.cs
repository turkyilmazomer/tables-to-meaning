namespace TablesToMeaning.Domain.Knowledge;

/// <summary>IRIs of the RDF, RDFS, OWL, SKOS and XSD terms the knowledge graph uses.</summary>
public static class RdfVocabulary
{
    /// <summary>RDF namespace.</summary>
    public const string Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";

    /// <summary>RDFS namespace.</summary>
    public const string Rdfs = "http://www.w3.org/2000/01/rdf-schema#";

    /// <summary>OWL namespace.</summary>
    public const string Owl = "http://www.w3.org/2002/07/owl#";

    /// <summary>SKOS namespace.</summary>
    public const string Skos = "http://www.w3.org/2004/02/skos/core#";

    /// <summary>XML Schema datatypes namespace.</summary>
    public const string Xsd = "http://www.w3.org/2001/XMLSchema#";

    /// <summary><c>rdf:type</c>.</summary>
    public const string Type = Rdf + "type";

    /// <summary><c>rdfs:label</c>.</summary>
    public const string Label = Rdfs + "label";

    /// <summary><c>skos:Concept</c>.</summary>
    public const string SkosConcept = Skos + "Concept";

    /// <summary><c>skos:inScheme</c>.</summary>
    public const string SkosInScheme = Skos + "inScheme";

    /// <summary><c>skos:prefLabel</c>.</summary>
    public const string SkosPrefLabel = Skos + "prefLabel";

    /// <summary><c>xsd:string</c>.</summary>
    public const string XsdString = Xsd + "string";
}
