using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Ontology;

/// <summary>
/// Maps a relational schema to an ontology in the spirit of the W3C Direct Mapping:
/// every table becomes a class, every column a data property and every foreign key an object property.
/// The output is deterministic for a given schema. This is <see cref="OntologyBuilder"/> without guided decisions.
/// </summary>
public static class DirectMapper
{
    /// <summary>Maps a schema to an ontology.</summary>
    /// <param name="schema">The schema (declared and inferred foreign keys).</param>
    /// <param name="baseIri">The ontology namespace IRI; must end with <c>/</c> or <c>#</c>.</param>
    /// <returns>The ontology.</returns>
    public static OntologyModel Map(SchemaModel schema, string baseIri) => OntologyBuilder.Build(schema, null, baseIri);
}
