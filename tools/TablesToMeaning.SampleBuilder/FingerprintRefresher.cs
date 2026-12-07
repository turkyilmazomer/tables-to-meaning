using System.Text.Json;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Querying;
using TablesToMeaning.Infrastructure.Samples;
using TablesToMeaning.Infrastructure.Serialization;
using TablesToMeaning.Infrastructure.Sqlite;

namespace TablesToMeaning.SampleBuilder;

/// <summary>
/// Recomputes the element fingerprints stored with the precomputed traces (<c>precomputed/queries.json</c>) after a
/// change to how fingerprints are computed. Each trace keeps the elements it relied on; only their hashes are computed
/// again, against the walkthrough's ontology (a scenario's against the ontology after its changes). No model is called.
/// </summary>
internal static class FingerprintRefresher
{
    public static async Task<int> RunAsync(string repositoryRoot, CommandLine command, CancellationToken cancellationToken)
    {
        var ids = command.Value("--samples")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            ?? [.. Directory.EnumerateDirectories(Path.Combine(repositoryRoot, "samples")).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];
        foreach (var sampleId in ids)
        {
            var path = Path.Combine(repositoryRoot, "samples", sampleId, "precomputed", FileQuestionCatalog.PrecomputedFileName);
            if (!File.Exists(path))
            {
                continue;
            }

            var stored = JsonSerializer.Deserialize<PrecomputedQueries>(await File.ReadAllTextAsync(path, cancellationToken), JsonDefaults.Options)
                ?? throw new InvalidOperationException($"{path} could not be read.");
            var (_, world, questions) = await QueryPrecomputer.LoadAsync(repositoryRoot, sampleId, cancellationToken);
            var refreshed = stored with
            {
                Questions = [.. stored.Questions.Select(question => question with { Ontology = Refresh(world, question.Ontology) })],
                Scenarios = [.. await Task.WhenAll(stored.Scenarios.Select(scenario => RefreshScenarioAsync(world, questions, scenario, cancellationToken)))],
            };
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(refreshed, SampleContext.IndentedJson) + "\n", cancellationToken);
            Console.WriteLine($"refreshed {path}");
        }

        return ExitCodes.Success;
    }

    private static QueryTrace Refresh(QueryWorld world, QueryTrace trace) =>
        trace.Elements.Count == 0 ? trace : trace with { Elements = world.Fingerprints(trace.Elements.Select(element => element.Id)) };

    private static async Task<PrecomputedScenario> RefreshScenarioAsync(QueryWorld world, SampleQuestions questions, PrecomputedScenario scenario, CancellationToken cancellationToken)
    {
        var definition = questions.Scenarios.FirstOrDefault(candidate => candidate.Id == scenario.ScenarioId)
            ?? throw new InvalidOperationException($"Unknown scenario {scenario.ScenarioId}.");
        var (state, _, error) = BreakItService.ApplyChanges(world, definition.Changes);
        if (state is null)
        {
            throw new InvalidOperationException($"Scenario {scenario.ScenarioId} is not valid: {error}");
        }

        var input = new QueryWorldInput(world.Schema, state, world.DatabasePath, world.Ontology.BaseIri, world.QualityNotes);
        var broken = await QueryWorldBuilder.BuildAsync(new SqliteGuardedExecutor(), SqlGuardSettings.Default.Timeout, input, cancellationToken);
        return scenario with { Trace = Refresh(broken, scenario.Trace) };
    }
}
