using TablesToMeaning.Application.Export;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Infrastructure.Semantics;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using VDS.RDF;
using VDS.RDF.Parsing;

namespace TablesToMeaning.Infrastructure.Tests;

/// <summary>
/// Exports read back to the same triples in every format, the OWL output is complete enough for OWL tools to load, and
/// leaving out provenance leaves plain OWL.
/// </summary>
public sealed class ExportTests
{
    private const string Owl = "http://www.w3.org/2002/07/owl#";
    private const string RdfType = "http://www.w3.org/1999/02/22-rdf-syntax-ns#type";
    private static readonly RdfExporter Exporter = new();

    [Theory]
    [MemberData(nameof(SampleDatabases.All), MemberType = typeof(SampleDatabases))]
    public async Task Every_format_reads_back_to_the_same_triples(string sampleId)
    {
        var ontology = (await SampleKnowledgeGraph.GetAsync(sampleId)).Ontology;
        var expected = TurtleOntologyProjector.BuildGraph(ontology);

        foreach (var format in Enum.GetValues<RdfFormat>())
        {
            var graph = Read(Exporter.Ontology(ontology, format, provenance: true), format);

            graph.Triples.Count.ShouldBe(expected.Triples.Count, $"{sampleId} {format}");
            graph.Difference(expected).AreEqual.ShouldBeTrue($"{sampleId} {format}");
        }
    }

    [Theory]
    [MemberData(nameof(SampleDatabases.All), MemberType = typeof(SampleDatabases))]
    public async Task The_owl_output_declares_the_ontology_and_types_every_element(string sampleId)
    {
        var ontology = (await SampleKnowledgeGraph.GetAsync(sampleId)).Ontology;
        var graph = Read(Exporter.Ontology(ontology, RdfFormat.RdfXml, provenance: false), RdfFormat.RdfXml);

        Typed(graph, ontology.BaseIri, Owl + "Ontology").ShouldBeTrue();
        ontology.Classes.Where(ontClass => ontClass.Role == TableRole.Concept).ShouldAllBe(ontClass => Typed(graph, ontology.BaseIri + ontClass.Id, Owl + "Class"));
        ontology.ObjectProperties.ShouldAllBe(property => Typed(graph, ontology.BaseIri + property.Id, Owl + "ObjectProperty"));
        ontology.DataProperties.ShouldAllBe(property => Typed(graph, ontology.BaseIri + property.Id, Owl + "DatatypeProperty"));
    }

    [Fact]
    public async Task Without_provenance_the_annotations_and_their_declarations_are_gone()
    {
        var ontology = (await SampleKnowledgeGraph.GetAsync(SampleDatabases.Aero)).Ontology;

        var with = Read(Exporter.Ontology(ontology, RdfFormat.Turtle, provenance: true), RdfFormat.Turtle);
        var without = Read(Exporter.Ontology(ontology, RdfFormat.Turtle, provenance: false), RdfFormat.Turtle);

        foreach (var iri in new[] { TablesToMeaningVocabulary.Provenance, TablesToMeaningVocabulary.SourceTable, TablesToMeaningVocabulary.SourceColumn })
        {
            with.GetTriplesWithPredicate(with.CreateUriNode(UriFactory.Root.Create(iri))).ShouldNotBeEmpty(iri);
        }

        foreach (var iri in TablesToMeaningVocabulary.AnnotationProperties)
        {
            var node = without.CreateUriNode(UriFactory.Root.Create(iri));
            without.GetTriplesWithPredicate(node).ShouldBeEmpty(iri);
            without.GetTriplesWithSubject(node).ShouldBeEmpty(iri);
        }

        without.Triples.Count.ShouldBeLessThan(with.Triples.Count);
    }

    [Fact]
    public async Task Mapping_and_shapes_convert_without_losing_triples()
    {
        var kg = await SampleKnowledgeGraph.GetAsync(SampleDatabases.Northwind);
        var mapping = new R2rmlWriter().ToTurtle(kg.Mapping);
        var shapes = new ShaclWriter().ToTurtle(kg.Shapes);

        foreach (var turtle in new[] { mapping, shapes })
        {
            var expected = Read(turtle, RdfFormat.Turtle);
            Exporter.Convert(turtle, RdfFormat.Turtle).ShouldBe(turtle);
            foreach (var format in new[] { RdfFormat.RdfXml, RdfFormat.JsonLd })
            {
                Read(Exporter.Convert(turtle, format), format).Difference(expected).AreEqual.ShouldBeTrue(format.ToString());
            }
        }
    }

    [Fact]
    public async Task The_aero_ontology_as_owl_rdf_xml()
    {
        var ontology = (await SampleKnowledgeGraph.GetAsync(SampleDatabases.Aero)).Ontology;

        var document = Exporter.Ontology(ontology, RdfFormat.RdfXml, provenance: false);

        document.ShouldStartWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        await Verify(document, extension: "rdf");
    }

    [Theory]
    [InlineData("https://example.com/onto/", true)]
    [InlineData("http://example.com/onto#", true)]
    [InlineData("https://example.com/onto", false)]
    [InlineData("urn:example:onto/", false)]
    [InlineData("not an iri/", false)]
    [InlineData("https://example.com/my onto/", false)]
    public void Base_iris_must_be_http_namespaces(string value, bool valid) => ExportService.IsBaseIri(value).ShouldBe(valid);

    private static Graph Read(string text, RdfFormat format)
    {
        var graph = new Graph();
        switch (format)
        {
            case RdfFormat.RdfXml:
                new RdfXmlParser().Load(graph, new StringReader(text));
                break;
            case RdfFormat.JsonLd:
                var store = new TripleStore();
                new JsonLdParser().Load(store, new StringReader(text));
                graph.Merge(store.Graphs.Single());
                break;
            default:
                new TurtleParser().Load(graph, new StringReader(text));
                break;
        }

        return graph;
    }

    private static bool Typed(Graph graph, string subject, string type) =>
        graph.ContainsTriple(new Triple(graph.CreateUriNode(UriFactory.Root.Create(subject)), graph.CreateUriNode(UriFactory.Root.Create(RdfType)), graph.CreateUriNode(UriFactory.Root.Create(type))));
}
