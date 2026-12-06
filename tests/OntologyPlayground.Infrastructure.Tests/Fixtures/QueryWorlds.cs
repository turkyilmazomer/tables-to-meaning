using System.Collections.Concurrent;
using OntologyPlayground.Application.Guided;
using OntologyPlayground.Application.KnowledgeGraph;
using OntologyPlayground.Application.Pipeline;
using OntologyPlayground.Application.Querying;
using OntologyPlayground.Domain.Guided;
using OntologyPlayground.Infrastructure.Samples;
using OntologyPlayground.Infrastructure.Sqlite;
using OntologyPlayground.Tests.Shared;

namespace OntologyPlayground.Infrastructure.Tests.Fixtures;

/// <summary>The world of a sample after following its walkthrough, as the Explore path answers questions (cached).</summary>
public static class QueryWorlds
{
    private static readonly ConcurrentDictionary<string, Lazy<Task<QueryWorld>>> Cache = new(StringComparer.Ordinal);

    public static Task<QueryWorld> GetAsync(string sampleId) =>
        Cache.GetOrAdd(sampleId, id => new Lazy<Task<QueryWorld>>(() => BuildAsync(id, null))).Value;

    /// <summary>Builds a world for other decisions on the same sample.</summary>
    public static async Task<QueryWorld> BuildAsync(string sampleId, GuidedSessionState? state)
    {
        var schema = await WalkthroughSchemas.ReadAsync(sampleId, CancellationToken.None);
        var walkthrough = SampleKnowledgeGraph.Walkthrough(sampleId);
        var input = new QueryWorldInput(
            schema,
            state ?? WalkthroughDecisions.Follow(schema, walkthrough),
            RepositoryPaths.SampleDatabase(sampleId),
            new PipelineSettings(PipelineSettings.DefaultBaseIri).NamespaceFor(sampleId),
            walkthrough.QualityNotes ?? []);
        return await QueryWorldBuilder.BuildAsync(new SqliteGuardedExecutor(), SqlGuardSettings.Default.Timeout, input, CancellationToken.None);
    }

    public static SampleQuestions Questions(string sampleId) =>
        FileQuestionCatalog.Parse(File.ReadAllText(Path.Combine(RepositoryPaths.Samples, sampleId, FileQuestionCatalog.QuestionsFileName)))
        ?? throw new InvalidOperationException($"No questions for {sampleId}.");

    public static QuestionAnsweringService Answering() => new(new SqliteGuardedExecutor(), SqlGuardSettings.Default);
}
