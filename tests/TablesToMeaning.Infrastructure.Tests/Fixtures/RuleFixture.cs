using TablesToMeaning.Domain;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Infrastructure.Tests.Fixtures;

/// <summary>A small ontology and data that make every reasoning rule fire at least once.</summary>
public static class RuleFixture
{
    public const string BaseIri = "https://example.org/test/";
    public const string Data = "https://example.org/test/data/";
    private static readonly Provenance Direct = Provenance.Direct(new Evidence("test", "test"));

    public static (OntologyModel Ontology, IReadOnlyList<GraphTriple> Asserted) Build()
    {
        static OntObjectProperty Property(string id, string domain, string range, PropertyCharacteristic[]? characteristics = null, string? inverse = null, string[]? super = null) =>
            new($"A.{id}", id, domain, range, id, characteristics ?? [], Direct, ObjectPropertySource.ForeignKey, inverse is null ? null : $"A.{inverse}", inverse, super?.Select(name => $"A.{name}").ToList());
        var ontology = new OntologyModel(
            BaseIri,
            [new OntClass("A", "A", "a", Direct), new OntClass("B", "B", "b", Direct), new OntClass("Color", "Color", "color", Direct, TableRole.Enumeration)],
            [
                Property("p", "A", "B", inverse: "q"),
                Property("s1", "A", "A", super: ["s2"]),
                Property("s2", "A", "A", super: ["s3"]),
                Property("s3", "A", "A"),
                Property("t", "A", "A", [PropertyCharacteristic.Transitive]),
                Property("y", "A", "A", [PropertyCharacteristic.Symmetric]),
                Property("h", "A", "Color"),
                Property("h2", "A", "Color"),
            ],
            [],
            [],
            [
                new OntValueClass("Red", "A (Red)", "A", "A.h", Data + "Color/red", Direct),
                new OntValueClass("DarkRed", "A (Dark red)", "Red", "A.h2", Data + "Color/darkred", Direct),
            ]);
        static GraphTriple Link(string subject, string predicate, string value) => new(Data + subject, BaseIri + predicate, GraphTerm.Iri(Data + value));
        static GraphTriple Typed(string subject, string classId) => new(Data + subject, RdfVocabulary.Type, GraphTerm.Iri(BaseIri + classId));
        return (ontology,
        [
            Link("x1", "A.p", "x2"),
            Link("x3", "A.q", "x4"),
            Link("x1", "A.s1", "x2"),
            Link("a", "A.t", "b"),
            Link("b", "A.t", "c"),
            Link("a", "A.y", "b"),
            Link("m", "A.h", "Color/red"),
            Typed("n", "Red"),
            Typed("k", "DarkRed"),
        ]);
    }
}
