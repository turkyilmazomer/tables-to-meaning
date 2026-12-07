using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Infrastructure.Serialization;

namespace TablesToMeaning.Infrastructure.Samples;

/// <summary>
/// Reads <c>samples/{id}/walkthrough.json</c> (cached). Step 1 expectations are role names; step 2–4 expectations
/// are objects; <c>dependsOn</c> lists the earlier choices an explanation assumes; step 4 items list
/// <c>alternatives</c>; <c>qualityNotes</c> explain data quality findings on columns.
/// </summary>
internal sealed partial class FileWalkthroughRepository(
    ISampleCatalog catalog,
    IOptions<SampleOptions> options,
    ILogger<FileWalkthroughRepository> logger) : IWalkthroughRepository
{
    private const string FileName = "walkthrough.json";
    private readonly ConcurrentDictionary<string, Walkthrough?> _cache = new(StringComparer.Ordinal);

    public Walkthrough? Find(string sampleId) =>
        catalog.Find(sampleId) is null ? null : _cache.GetOrAdd(sampleId, Load);

    /// <summary>Parses a walkthrough document.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The walkthrough.</returns>
    public static Walkthrough Parse(string json)
    {
        var document = JsonSerializer.Deserialize<WalkthroughDocument>(json, JsonDefaults.Options)
            ?? throw new JsonException("Empty walkthrough document.");
        return new Walkthrough(
            document.Database,
            [.. document.Steps.Select(step => new WalkthroughStep(
                step.Step,
                step.Intro,
                [.. step.Items.Select(item => new WalkthroughItem(
                    item.Target,
                    ParseExpected(step.Step, item.Expected),
                    item.Explanation,
                    [.. (item.DependsOn ?? []).Select(assumption => new WalkthroughAssumption(assumption.Step, assumption.Target, assumption.Role, assumption.Label))],
                    item.Alternatives is null ? null : [.. item.Alternatives.Select(alternative => ParseExpected(step.Step, alternative))]))]))],
            document.QualityNotes is null ? null : [.. document.QualityNotes.Select(note => new QualityNote(note.Target, note.Explanation))]);
    }

    private static DecisionValue ParseExpected(GuidedStepKind step, JsonElement expected) => step switch
    {
        GuidedStepKind.ClassifyTables => new DecisionValue(Role: Enum.Parse<TableRole>(expected.GetString()!, ignoreCase: false)),
        GuidedStepKind.NameConcepts => new DecisionValue(Name: expected.Deserialize<NameValue>(JsonDefaults.Options)),
        GuidedStepKind.DefineRelationships => new DecisionValue(Relationship: expected.Deserialize<RelationshipValue>(JsonDefaults.Options)),
        GuidedStepKind.DefineMetrics => new DecisionValue(Metric: expected.Deserialize<MetricValue>(JsonDefaults.Options)),
        _ => throw new JsonException($"Walkthroughs do not cover step {step}."),
    };

    private Walkthrough? Load(string sampleId)
    {
        var path = Path.Combine(options.Value.Path, sampleId, FileName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
        {
            LogInvalid(exception, sampleId);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Walkthrough for sample {SampleId} is invalid and was ignored.")]
    private partial void LogInvalid(Exception exception, string sampleId);

    private sealed record WalkthroughDocument(string Database, IReadOnlyList<StepDocument> Steps, IReadOnlyList<QualityNoteDocument>? QualityNotes);

    private sealed record QualityNoteDocument(string Target, string Explanation);

    private sealed record StepDocument(GuidedStepKind Step, string Intro, IReadOnlyList<ItemDocument> Items);

    private sealed record ItemDocument(string Target, JsonElement Expected, string Explanation, IReadOnlyList<AssumptionDocument>? DependsOn, IReadOnlyList<JsonElement>? Alternatives);

    private sealed record AssumptionDocument(GuidedStepKind Step, string Target, TableRole? Role, string? Label);
}
