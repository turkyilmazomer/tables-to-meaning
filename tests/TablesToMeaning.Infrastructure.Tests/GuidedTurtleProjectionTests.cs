using Microsoft.Extensions.Logging.Abstractions;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Infrastructure.Samples;
using TablesToMeaning.Infrastructure.Semantics;
using TablesToMeaning.Infrastructure.Sqlite;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using TablesToMeaning.Tests.Shared;
using VDS.RDF;
using VDS.RDF.Parsing;

namespace TablesToMeaning.Infrastructure.Tests;

/// <summary>Turtle snapshots of the ontology after the guided steps 1–3.</summary>
public sealed class GuidedTurtleProjectionTests
{
    private readonly TurtleOntologyProjector _projector = new();

    [Fact]
    public async Task ChinookWalkthrough() =>
        await Verify(await ProjectAsync(SampleDatabases.Chinook, followWalkthrough: true), extension: "ttl");

    [Fact]
    public async Task ChinookSuggestions() =>
        await Verify(await ProjectAsync(SampleDatabases.Chinook, followWalkthrough: false), extension: "ttl");

    [Fact]
    public async Task NorthwindWalkthrough() =>
        await Verify(await ProjectAsync(SampleDatabases.Northwind, followWalkthrough: true), extension: "ttl");

    [Fact]
    public async Task Walkthrough_output_parses_and_contains_schemes_chains_and_inverses()
    {
        var graph = new Graph();
        new TurtleParser().Load(graph, new StringReader(await ProjectAsync(SampleDatabases.Chinook, followWalkthrough: true)));

        Contains(graph, "Genre", "http://www.w3.org/1999/02/22-rdf-syntax-ns#type", "http://www.w3.org/2004/02/skos/core#ConceptScheme").ShouldBeTrue();
        Contains(graph, "Employee.reportsTo", "http://www.w3.org/2000/01/rdf-schema#subPropertyOf", Iri("Employee.reportsToChain")).ShouldBeTrue();
        Contains(graph, "Employee.reportsToChain", "http://www.w3.org/1999/02/22-rdf-syntax-ns#type", "http://www.w3.org/2002/07/owl#TransitiveProperty").ShouldBeTrue();
        Contains(graph, "Track.inPlaylist", "http://www.w3.org/2002/07/owl#inverseOf", Iri("Playlist.contains")).ShouldBeTrue();
        graph.GetTriplesWithSubject(graph.CreateUriNode(new Uri(Iri("PlaylistTrack")))).ShouldBeEmpty();
    }

    private static string Iri(string localName) => "https://example.org/tables-to-meaning/chinook/" + localName;

    private static bool Contains(Graph graph, string subject, string predicate, string obj) =>
        graph.ContainsTriple(new Triple(
            graph.CreateUriNode(new Uri(Iri(subject))),
            graph.CreateUriNode(new Uri(predicate)),
            graph.CreateUriNode(new Uri(obj))));

    private async Task<string> ProjectAsync(string sampleId, bool followWalkthrough)
    {
        var schema = await new SqliteSchemaReader().ReadAsync(SampleDatabases.Ingested(sampleId), TestContext.Current.CancellationToken);
        var state = followWalkthrough ? GuidedPaths.FollowWalkthrough(schema, LoadWalkthrough(sampleId)) : GuidedPaths.FollowSuggestions(schema);
        var ontology = OntologyBuilder.Build(schema, state, new PipelineSettings(PipelineSettings.DefaultBaseIri).NamespaceFor(sampleId));
        return _projector.ToTurtle(ontology);
    }

    private static Walkthrough LoadWalkthrough(string sampleId)
    {
        var options = Microsoft.Extensions.Options.Options.Create(new SampleOptions { Path = RepositoryPaths.Samples });
        return new FileWalkthroughRepository(
            new FileSampleCatalog(options, NullLogger<FileSampleCatalog>.Instance),
            options,
            NullLogger<FileWalkthroughRepository>.Instance).Find(sampleId)
            ?? throw new InvalidOperationException($"No walkthrough for {sampleId}.");
    }
}
