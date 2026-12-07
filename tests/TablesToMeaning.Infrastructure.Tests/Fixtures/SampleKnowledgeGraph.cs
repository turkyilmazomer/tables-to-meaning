using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Mapping;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Shapes;
using TablesToMeaning.Infrastructure.Samples;
using TablesToMeaning.Infrastructure.Semantics;
using TablesToMeaning.Infrastructure.Sqlite;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests.Fixtures;

/// <summary>The knowledge graph of a bundled sample after following its walkthrough (built once per sample and cached).</summary>
/// <param name="SampleId">The sample.</param>
/// <param name="Schema">Schema and profiles.</param>
/// <param name="State">The walkthrough's decisions.</param>
/// <param name="Ontology">The ontology.</param>
/// <param name="Mapping">The R2RML mapping.</param>
/// <param name="Shapes">The SHACL shapes.</param>
/// <param name="Asserted">Materialized triples.</param>
/// <param name="Reasoning">Inferences.</param>
/// <param name="Validation">SHACL findings.</param>
public sealed record SampleKnowledgeGraph(
    string SampleId,
    SessionSchema Schema,
    GuidedSessionState State,
    OntologyModel Ontology,
    MappingModel Mapping,
    ShapeModel Shapes,
    MaterializationResult Asserted,
    ReasoningResult Reasoning,
    ValidationOutcome Validation)
{
    private static readonly ConcurrentDictionary<string, Lazy<Task<SampleKnowledgeGraph>>> Cache = new(StringComparer.Ordinal);

    public static Task<SampleKnowledgeGraph> GetAsync(string sampleId) =>
        Cache.GetOrAdd(sampleId, id => new Lazy<Task<SampleKnowledgeGraph>>(() => BuildAsync(id))).Value;

    public static async Task<SampleKnowledgeGraph> BuildAsync(string sampleId, long limit = KnowledgeGraphSettings.DefaultMaxTriples)
    {
        var cancellationToken = CancellationToken.None;
        var schema = await WalkthroughSchemas.ReadAsync(sampleId, cancellationToken);
        var profiles = await new SqliteProfiler().ProfileAsync(SampleDatabases.Ingested(sampleId), schema, cancellationToken);
        var state = GuidedPaths.FollowWalkthrough(schema, Walkthrough(sampleId));
        var path = RepositoryPaths.SampleDatabase(sampleId);
        var guard = new SqliteGuardedExecutor();
        var members = await EnumerationMemberReader.ReadAsync(guard, path, schema, state, TimeSpan.FromSeconds(5), cancellationToken);
        var ontology = OntologyBuilder.Build(schema, state, new PipelineSettings(PipelineSettings.DefaultBaseIri).NamespaceFor(sampleId), members);
        var mapping = MappingBuilder.Build(schema, state, ontology);
        var shapes = ShapeBuilder.Build(schema, profiles, ontology);
        var reasoner = new RuleReasoner();
        var asserted = await new SqliteMaterializer(guard, KnowledgeGraphSettings.Default).MaterializeAsync(path, mapping, limit, cancellationToken);
        var reasoning = await reasoner.ReasonAsync(ontology, asserted.Triples, limit - asserted.Triples.Count, cancellationToken);
        var validation = await new ShaclValidator().ValidateAsync(shapes, ontology, asserted.Triples, reasoning.Inferred, cancellationToken);
        return new SampleKnowledgeGraph(sampleId, new SessionSchema(schema, profiles), state, ontology, mapping, shapes, asserted, reasoning, validation);
    }

    public static Walkthrough Walkthrough(string sampleId)
    {
        var options = Options.Create(new SampleOptions { Path = RepositoryPaths.Samples });
        return new FileWalkthroughRepository(new FileSampleCatalog(options, NullLogger<FileSampleCatalog>.Instance), options, NullLogger<FileWalkthroughRepository>.Instance)
            .Find(sampleId) ?? throw new InvalidOperationException($"No walkthrough for {sampleId}.");
    }

    public IEnumerable<InferredTriple> InferredBy(string ruleId) => Reasoning.Inferred.Where(inference => inference.RuleId == ruleId);
}
