using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Application.Ports;

/// <summary>RDF serializations an export can use.</summary>
public enum RdfFormat
{
    /// <summary>Turtle.</summary>
    Turtle,

    /// <summary>RDF/XML (the format OWL tools such as Protégé open by default).</summary>
    RdfXml,

    /// <summary>JSON-LD.</summary>
    JsonLd,
}

/// <summary>Writes the ontology and other Turtle artifacts in the export formats.</summary>
public interface IRdfExporter
{
    /// <summary>Serializes the ontology.</summary>
    /// <param name="ontology">The ontology.</param>
    /// <param name="format">The format.</param>
    /// <param name="provenance">Keep the provenance annotations (source table, column, foreign key, provenance kind, confidence).</param>
    /// <returns>The document.</returns>
    string Ontology(OntologyModel ontology, RdfFormat format, bool provenance);

    /// <summary>Converts a Turtle document (an R2RML mapping, SHACL shapes) to another format.</summary>
    /// <param name="turtle">The Turtle document.</param>
    /// <param name="format">The format.</param>
    /// <returns>The document.</returns>
    string Convert(string turtle, RdfFormat format);
}
