using System.Text.Json;
using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Application.Llm;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Suggestions;
using TablesToMeaning.Infrastructure.Samples;
using TablesToMeaning.Infrastructure.Serialization;
using TablesToMeaning.Infrastructure.Sqlite;

namespace TablesToMeaning.SampleBuilder;

/// <summary>A bundled sample as the pipeline sees it before AI suggestions: schema, rule-inferred references, profiles.</summary>
internal sealed record SampleContext(string Id, string Folder, IngestedDatabase Database, SessionSchema Schema, string Checksum)
{
    public const string DefaultModel = "claude-opus-5-5";

    public static readonly JsonSerializerOptions IndentedJson = new(JsonDefaults.Options) { WriteIndented = true };

    public string PrecomputedFolder => Path.Combine(Folder, "precomputed");

    public static async Task<SampleContext> LoadAsync(string repositoryRoot, string sampleId, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(repositoryRoot, "samples", sampleId);
        var path = Path.Combine(folder, "db.sqlite");
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"No sample database at {path}.");
        }

        var checksum = await Checksums.ReadExpectedAsync(path, cancellationToken)
            ?? throw new InvalidOperationException($"No checksum file for {path}.");
        var database = new IngestedDatabase(path, new FileInfo(path).Length, 0);
        var schema = await new SqliteSchemaReader().ReadAsync(database, cancellationToken);
        var inferred = await new NameAndCoverageForeignKeyInferrer().InferAsync(database, schema, cancellationToken);
        var withInferred = schema.WithForeignKeys(inferred);
        var profiles = await new SqliteProfiler().ProfileAsync(database, withInferred, cancellationToken);
        return new SampleContext(sampleId, folder, database, new SessionSchema(withInferred, profiles), checksum);
    }

    /// <summary>Where a suggestion set is stored: the app reads the default model's files; other models are for evaluation only.</summary>
    public string SuggestionPath(LlmDataPolicy policy, string model) => model == DefaultModel
        ? Path.Combine(PrecomputedFolder, PrecomputedSuggestionRepository.FileName(policy))
        : Path.Combine(PrecomputedFolder, "evaluation", $"{Path.GetFileNameWithoutExtension(PrecomputedSuggestionRepository.FileName(policy))}.{model}.json");

    /// <summary>Reads a stored suggestion set; null when missing or stale (other prompt version or database).</summary>
    public LlmSuggestionSet? ReadSuggestions(LlmDataPolicy policy, string model)
    {
        var path = SuggestionPath(policy, model);
        if (!File.Exists(path))
        {
            return null;
        }

        var set = JsonSerializer.Deserialize<LlmSuggestionSet>(File.ReadAllText(path), JsonDefaults.Options);
        return set is not null && set.Run.PromptVersion == PromptBuilder.Version && set.Run.DatabaseChecksum == Checksum ? set : null;
    }

    public Walkthrough? ReadWalkthrough()
    {
        var path = Path.Combine(Folder, "walkthrough.json");
        return File.Exists(path) ? FileWalkthroughRepository.Parse(File.ReadAllText(path)) : null;
    }
}
