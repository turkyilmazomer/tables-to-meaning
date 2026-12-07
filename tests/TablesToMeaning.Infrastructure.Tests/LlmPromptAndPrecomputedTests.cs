using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TablesToMeaning.Application.Llm;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Domain.Suggestions;
using TablesToMeaning.Infrastructure.Samples;
using TablesToMeaning.Infrastructure.Serialization;
using TablesToMeaning.Infrastructure.Sqlite;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class LlmPromptAndPrecomputedTests : IDisposable
{
    private const string Checksum = "0123abcd";

    private readonly DirectoryInfo _samples = Directory.CreateTempSubdirectory("op-precomputed-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(LlmDataPolicy.Full)]
    [InlineData(LlmDataPolicy.SchemaOnly)]
    public async Task AeroFlightPrompt(LlmDataPolicy policy)
    {
        var schema = await AeroSessionSchemaAsync();

        var prompt = LlmSuggestionService.Preview(schema, policy).Single(table => table.Table == "FLT").User;

        await Verify(prompt, extension: "txt").UseParameters(policy);
    }

    [Fact]
    public async Task Loads_precomputed_suggestions_that_match_the_prompt_version_and_database()
    {
        WriteSample("demo", Set(PromptBuilder.Version, Checksum), LlmDataPolicy.Full);

        var set = await Repository().FindAsync("demo", LlmDataPolicy.Full, Token);

        set.ShouldNotBeNull().Run.ServedModels.ShouldBe(["claude-opus-5-5"]);
        set.Find("FLT")!.Name!.Value.ColumnLabels!["DEP_STN"].ShouldBe("Departure airport");
        (await Repository().FindAsync("demo", LlmDataPolicy.SchemaOnly, Token)).ShouldBeNull();
        (await Repository().FindAsync("missing", LlmDataPolicy.Full, Token)).ShouldBeNull();
    }

    [Theory]
    [InlineData("m0-old", Checksum)]
    [InlineData(PromptBuilder.Version, "ffff")]
    public async Task Ignores_stale_precomputed_suggestions(string promptVersion, string checksum)
    {
        WriteSample("demo", Set(promptVersion, checksum), LlmDataPolicy.SchemaOnly);

        (await Repository().FindAsync("demo", LlmDataPolicy.SchemaOnly, Token)).ShouldBeNull();
    }

    [Fact]
    public async Task The_bundled_aero_suggestions_are_current_when_present()
    {
        var folder = Path.Combine(RepositoryPaths.Samples, SampleDatabases.Aero, "precomputed");
        var repository = new PrecomputedSuggestionRepository(
            Options.Create(new SampleOptions { Path = RepositoryPaths.Samples }),
            NullLogger<PrecomputedSuggestionRepository>.Instance);

        foreach (var policy in new[] { LlmDataPolicy.Full, LlmDataPolicy.SchemaOnly })
        {
            if (File.Exists(Path.Combine(folder, PrecomputedSuggestionRepository.FileName(policy))))
            {
                (await repository.FindAsync(SampleDatabases.Aero, policy, Token)).ShouldNotBeNull($"{policy} suggestions are stale; run the precompute command again.");
            }
        }
    }

    public void Dispose()
    {
        _samples.Refresh();
        if (_samples.Exists)
        {
            _samples.Delete(recursive: true);
        }
    }

    private static async Task<SessionSchema> AeroSessionSchemaAsync()
    {
        var database = SampleDatabases.Ingested(SampleDatabases.Aero);
        var schema = await new SqliteSchemaReader().ReadAsync(database, Token);
        var inferred = await new NameAndCoverageForeignKeyInferrer().InferAsync(database, schema, Token);
        var withInferred = schema.WithForeignKeys(inferred);
        var profiles = await new SqliteProfiler().ProfileAsync(database, withInferred, Token);
        return new SessionSchema(withInferred, profiles);
    }

    private static LlmSuggestionSet Set(string promptVersion, string checksum) => new(
        new LlmRunInfo("Anthropic", "claude-opus-5-5", ["claude-opus-5-5"], promptVersion, LlmDataPolicy.Full, DateTimeOffset.UnixEpoch, checksum, 100, 50),
        [
            new LlmTableSuggestion(
                "FLT",
                "claude-opus-5-5",
                null,
                new LlmProposal<Domain.Guided.NameValue>(
                    new Domain.Guided.NameValue("Scheduled Flight", "A flight in the timetable.", ["Flight"], new Dictionary<string, string> { ["DEP_STN"] = "Departure airport" }),
                    0.9,
                    "Flight numbers.",
                    []),
                [],
                [],
                []),
        ]);

    private PrecomputedSuggestionRepository Repository() =>
        new(Options.Create(new SampleOptions { Path = _samples.FullName }), NullLogger<PrecomputedSuggestionRepository>.Instance);

    private void WriteSample(string sampleId, LlmSuggestionSet set, LlmDataPolicy policy)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_samples.FullName, sampleId, "precomputed")).Parent!.FullName;
        File.WriteAllText(Path.Combine(folder, "db.sqlite.sha256"), $"{Checksum}  db.sqlite\n");
        File.WriteAllText(Path.Combine(folder, "precomputed", PrecomputedSuggestionRepository.FileName(policy)), JsonSerializer.Serialize(set, JsonDefaults.Options));
    }
}
