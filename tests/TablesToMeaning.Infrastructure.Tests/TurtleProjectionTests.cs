using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Infrastructure.Semantics;
using TablesToMeaning.Infrastructure.Sqlite;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using VDS.RDF;
using VDS.RDF.Parsing;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class TurtleProjectionTests
{
    private readonly TurtleOntologyProjector _projector = new();

    [Fact]
    public async Task Northwind() =>
        await Verify(_projector.ToTurtle(await DirectMapAsync(SampleDatabases.Ingested(SampleDatabases.Northwind), SampleDatabases.Northwind)), extension: "ttl");

    [Fact]
    public async Task Chinook() =>
        await Verify(_projector.ToTurtle(await DirectMapAsync(SampleDatabases.Ingested(SampleDatabases.Chinook), SampleDatabases.Chinook)), extension: "ttl");

    [Fact]
    public async Task InferredForeignKeys()
    {
        await using var database = await TestDatabase.CreateAsync("no-foreign-keys.sql", TestContext.Current.CancellationToken);
        await Verify(_projector.ToTurtle(await DirectMapAsync(database.AsIngested(), "no-foreign-keys")), extension: "ttl");
    }

    [Fact]
    public async Task Output_does_not_depend_on_element_order()
    {
        var ontology = await DirectMapAsync(SampleDatabases.Ingested(SampleDatabases.Chinook), SampleDatabases.Chinook);
        var reversed = ontology with
        {
            Classes = [.. ontology.Classes.Reverse()],
            DataProperties = [.. ontology.DataProperties.Reverse()],
            ObjectProperties = [.. ontology.ObjectProperties.Reverse()],
        };

        _projector.ToTurtle(reversed).ShouldBe(_projector.ToTurtle(ontology));
    }

    [Theory]
    [MemberData(nameof(SampleDatabases.All), MemberType = typeof(SampleDatabases))]
    public async Task Output_is_valid_Turtle_with_every_element(string sampleId)
    {
        var ontology = await DirectMapAsync(SampleDatabases.Ingested(sampleId), sampleId);
        var graph = new Graph();

        new TurtleParser().Load(graph, new StringReader(_projector.ToTurtle(ontology)));

        graph.Triples.Count.ShouldBe(TurtleOntologyProjector.BuildGraph(ontology).Triples.Count);
        graph.GetTriplesWithObject(graph.CreateUriNode(new Uri("http://www.w3.org/2002/07/owl#Class"))).Count()
            .ShouldBe(ontology.Classes.Count);
    }

    [Fact]
    public async Task Confidence_values_keep_their_decimal_datatype_after_parsing()
    {
        await using var database = await TestDatabase.CreateAsync("no-foreign-keys.sql", TestContext.Current.CancellationToken);
        var graph = new Graph();
        new TurtleParser().Load(graph, new StringReader(_projector.ToTurtle(await DirectMapAsync(database.AsIngested(), "no-foreign-keys"))));

        var confidences = graph.GetTriplesWithPredicate(graph.CreateUriNode(new Uri("https://example.org/tables-to-meaning/vocab#confidence")))
            .Select(triple => (ILiteralNode)triple.Object)
            .ToList();

        confidences.Count.ShouldBe(4);
        confidences.ShouldAllBe(literal => literal.DataType.AbsoluteUri == "http://www.w3.org/2001/XMLSchema#decimal");
    }

    private static async Task<OntologyModel> DirectMapAsync(Application.Ingest.IngestedDatabase database, string namespaceSegment)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var schema = await new SqliteSchemaReader().ReadAsync(database, cancellationToken);
        var inferred = await new NameAndCoverageForeignKeyInferrer().InferAsync(database, schema, cancellationToken);
        var settings = new PipelineSettings(PipelineSettings.DefaultBaseIri);
        return DirectMapper.Map(schema.WithForeignKeys(inferred), settings.NamespaceFor(namespaceSegment));
    }
}
