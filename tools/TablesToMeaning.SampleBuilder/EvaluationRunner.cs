using System.Globalization;
using System.Text;
using TablesToMeaning.Application.Llm;
using TablesToMeaning.Application.Suggestions;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Domain.Suggestions;
using TablesToMeaning.Infrastructure.Sqlite;

namespace TablesToMeaning.SampleBuilder;

/// <summary>
/// Writes <c>docs/evaluation.md</c>: rules versus stored AI suggestions versus combined policies, per sample and step,
/// with the per-step policy choice and a model recommendation. Reads files only; never calls a model.
/// </summary>
internal static class EvaluationRunner
{
    private const string SonnetModel = "claude-sonnet-5-5";
    private const double PercentScale = 100;

    /// <summary>
    /// Opus stays the Build-path default only when it beats Sonnet by more than this many points over all samples. With
    /// about a hundred items, a difference of a few items can be chance; Sonnet costs half.
    /// </summary>
    private const double OpusMarginPoints = 5;

    private static readonly StepPolicy[] PolicyOrder = [StepPolicy.RulesOnly, StepPolicy.RuleFirst, StepPolicy.LlmFirst];

    private const string LocalLabel = "Local model (functional check)";
    private const string OpusFullLabel = "AI only: Opus, full";
    private const string SonnetFullLabel = "AI only: Sonnet, full";

    /// <summary>Stored suggestion sets to compare. The local-model check is optional and only run on some samples.</summary>
    private static readonly (string Label, LlmDataPolicy Policy, string Model, bool Optional)[] Sets =
    [
        (OpusFullLabel, LlmDataPolicy.Full, SampleContext.DefaultModel, false),
        ("AI only: Opus, schema-only", LlmDataPolicy.SchemaOnly, SampleContext.DefaultModel, false),
        (SonnetFullLabel, LlmDataPolicy.Full, SonnetModel, false),
        (LocalLabel, LlmDataPolicy.Full, LlmPrecomputer.LocalModelKey, true),
    ];

    public static async Task<int> RunAsync(string repositoryRoot, CommandLine command, CancellationToken cancellationToken)
    {
        var ids = command.Value("--samples")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            ?? [.. Directory.EnumerateDirectories(Path.Combine(repositoryRoot, "samples")).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];
        var results = new List<SampleResult>();
        foreach (var id in ids)
        {
            var sample = await SampleContext.LoadAsync(repositoryRoot, id, cancellationToken);
            if (sample.ReadWalkthrough() is { } walkthrough)
            {
                results.Add(await EvaluateAsync(sample, walkthrough, cancellationToken));
            }
        }

        var path = Path.Combine(repositoryRoot, "docs", "evaluation.md");
        await File.WriteAllTextAsync(path, Report(results), cancellationToken);
        Console.WriteLine($"wrote     {path}");
        return ExitCodes.Success;
    }

    private static async Task<SampleResult> EvaluateAsync(SampleContext sample, Walkthrough walkthrough, CancellationToken cancellationToken)
    {
        var columns = new List<(string Label, ColumnScore Score)> { ("Rules", SuggestionEvaluator.Score(sample.Schema.Schema, walkthrough, SuggestionEvaluator.RulesOnly)) };
        var notes = new List<string>();
        var policies = new Dictionary<StepPolicy, ColumnScore>();
        foreach (var (label, policy, model, optional) in Sets)
        {
            var set = sample.ReadSuggestions(policy, model);
            if (set is null && optional)
            {
                continue;
            }

            if (set is null)
            {
                notes.Add($"{label}: no current suggestion file (run `precompute --sample {sample.Id} --data-policy {(policy == LlmDataPolicy.Full ? "full" : "schema-only")} --model {model}`).");
                continue;
            }

            var (updated, accepted) = await LlmSchemaUpdater.ApplyAsync(sample.Schema, set, sample.Database, new NameAndCoverageForeignKeyInferrer(), cancellationToken);
            var schema = updated.Schema;
            columns.Add((label, SuggestionEvaluator.Score(schema, walkthrough, SuggestionEvaluator.AiOnly(set))));
            notes.Add($"{label}: served by {string.Join(", ", set.Run.ServedModels)}; {set.Run.InputTokens} input / {set.Run.OutputTokens} output tokens; "
                + $"{accepted} proposed reference(s) confirmed by coverage{References(schema)}; {set.Tables.Sum(table => table.Errors.Count)} problem(s) dropped after repair.");
            if (model == SampleContext.DefaultModel && policy == LlmDataPolicy.Full)
            {
                notes.Add($"{label}, relationship names that differ from the walkthrough: {NameDifferences(set, walkthrough)}.");
                foreach (var stepPolicy in PolicyOrder)
                {
                    policies[stepPolicy] = SuggestionEvaluator.Score(schema, walkthrough, stepPolicy == StepPolicy.RulesOnly ? SuggestionEvaluator.RulesOnly : SuggestionEvaluator.Policy(set, stepPolicy));
                }
            }

            if (model == SonnetModel)
            {
                columns.Add(("Sonnet, LLM-first", SuggestionEvaluator.Score(schema, walkthrough, SuggestionEvaluator.Policy(set, StepPolicy.LlmFirst))));
            }
        }

        return new SampleResult(sample.Id, columns, policies, notes);
    }

    private static string NameDifferences(LlmSuggestionSet set, Walkthrough walkthrough)
    {
        var differences = set.Tables
            .SelectMany(table => table.Relationships)
            .Select(relationship => (relationship.TargetId, Suggested: relationship.Proposal.Value.Name, Expected: walkthrough.Find(GuidedStepKind.DefineRelationships, relationship.TargetId)?.Expected.Relationship?.Name))
            .Where(item => item.Expected is not null && !string.Equals(item.Suggested, item.Expected, StringComparison.OrdinalIgnoreCase))
            .Select(item => $"{item.TargetId} {item.Suggested} ({item.Expected})")
            .ToList();
        return differences.Count == 0 ? "none" : string.Join(", ", differences);
    }

    private static string References(SchemaModel schema)
    {
        var proposed = schema.ForeignKeys.Where(foreignKey => foreignKey.Provenance.Evidence.Any(evidence => evidence.Kind == LlmSchemaUpdater.ProposalEvidence)).Select(foreignKey => foreignKey.Id).ToList();
        return proposed.Count == 0 ? string.Empty : $" ({string.Join(", ", proposed)})";
    }

    private static string Report(IReadOnlyList<SampleResult> results)
    {
        var text = new StringBuilder();
        text.AppendLine("# Suggestion evaluation").AppendLine();
        text.AppendLine($"Generated by `dotnet run --project tools/TablesToMeaning.SampleBuilder -- evaluate` (prompt version `{PromptBuilder.Version}`). It reads the stored suggestions and never calls a model.").AppendLine();
        text.AppendLine("Every walkthrough item counts. An item is a miss when the schema does not have it (a reference nobody found) or when the source gives no suggestion. "
            + "Matching is the in-app comparison: role; label or a synonym; relationship name, direction and characteristics. "
            + "\"Structure\" ignores relationship names. Combined policies use the Opus full-data suggestions at confidence ≥ "
            + SuggestionPolicySettings.DefaultThreshold.ToString("0.0", CultureInfo.InvariantCulture) + ":").AppendLine();
        text.AppendLine("- **LLM-first:** the AI suggestion when it is confident enough, otherwise the rule.");
        text.AppendLine("- **Rule-first:** the rule when a specific rule fired (C1, C2, R4, R5); the AI suggestion only where the rule gave its default (C3, N1–N4, R1–R3).");
        text.AppendLine("- **Mixed:** per step, the best of rules only, rule-first and LLM-first over all samples (ties go to the option that relies less on the AI).").AppendLine();
        text.AppendLine($"\"{LocalLabel}\" is a small model run locally through Ollama (`precompute --provider ollama`). It shows that the free local path works end to end; "
            + "it is not used for the policy choice or the model recommendation.").AppendLine();

        var mixed = ChooseMixed(results);
        foreach (var result in results)
        {
            AppendSample(text, result, mixed);
        }

        AppendChoice(text, results, mixed);
        AppendModelRecommendation(text, results);
        return text.ToString();
    }

    private static Dictionary<GuidedStepKind, StepPolicy> ChooseMixed(IReadOnlyList<SampleResult> results)
    {
        var choice = new Dictionary<GuidedStepKind, StepPolicy>();
        foreach (var step in SuggestionEvaluator.Steps)
        {
            var scored = PolicyOrder
                .Where(policy => results.Any(result => result.Policies.ContainsKey(policy)))
                .Select(policy => (Policy: policy, Matched: results.Sum(result => result.Policies.TryGetValue(policy, out var score) ? score.Steps[step].Matched : 0)))
                .ToList();
            choice[step] = scored.Count == 0 ? StepPolicy.RulesOnly : scored.First(candidate => candidate.Matched == scored.Max(best => best.Matched)).Policy;
        }

        return choice;
    }

    private static void AppendSample(StringBuilder text, SampleResult result, Dictionary<GuidedStepKind, StepPolicy> mixed)
    {
        var columns = result.Columns.ToList();
        if (result.Policies.Count > 0)
        {
            columns.Add(("LLM-first", result.Policies[StepPolicy.LlmFirst]));
            columns.Add(("Rule-first", result.Policies[StepPolicy.RuleFirst]));
            var steps = SuggestionEvaluator.Steps.ToDictionary(step => step, step => result.Policies[mixed[step]].Steps[step]);
            columns.Add(("Mixed", new ColumnScore(steps, 0)));
        }

        text.AppendLine($"## {result.SampleId}").AppendLine();
        text.AppendLine("| Step | " + string.Join(" | ", columns.Select(column => column.Label)) + " |");
        text.AppendLine("|---|" + string.Concat(columns.Select(_ => "---:|")));
        foreach (var step in SuggestionEvaluator.Steps)
        {
            text.AppendLine($"| {StepName(step)} | " + string.Join(" | ", columns.Select(column => Cell(column.Score.Steps[step].Matched, column.Score.Steps[step].Total))) + " |");
        }

        var relationships = GuidedStepKind.DefineRelationships;
        text.AppendLine("| Relationships (structure) | " + string.Join(" | ", columns.Select(column => Cell(column.Score.Steps[relationships].Structure, column.Score.Steps[relationships].Total))) + " |");
        text.AppendLine("| **Total** | " + string.Join(" | ", columns.Select(column => Cell(column.Score.Total.Matched, column.Score.Total.Total))) + " |");
        text.AppendLine("| Items the walkthrough does not have | " + string.Join(" | ", columns.Select(column => column.Score.ExtraItems.ToString(CultureInfo.InvariantCulture))) + " |").AppendLine();
        foreach (var note in result.Notes)
        {
            text.AppendLine($"- {note}");
        }

        text.AppendLine();
    }

    private static void AppendChoice(StringBuilder text, IReadOnlyList<SampleResult> results, Dictionary<GuidedStepKind, StepPolicy> mixed)
    {
        text.AppendLine("## Policy per step").AppendLine();
        if (!results.Any(result => result.Policies.Count > 0))
        {
            text.AppendLine("No Opus full-data suggestions yet; every step stays on rules only until they exist.").AppendLine();
            return;
        }

        foreach (var step in SuggestionEvaluator.Steps)
        {
            var matched = PolicyOrder.ToDictionary(policy => policy, policy => results.Sum(result => result.Policies.TryGetValue(policy, out var score) ? score.Steps[step].Matched : 0));
            var total = results.Sum(result => result.Policies.Count > 0 ? result.Policies[StepPolicy.RulesOnly].Steps[step].Total : 0);
            var totals = string.Join(", ", PolicyOrder.Select(policy => $"{PolicyName(policy)} {matched[policy]}"));
            text.AppendLine($"- **{StepName(step)}: {PolicyName(mixed[step])}.** Matched of {total}: {totals}. {Rationale(mixed[step], matched)}");
        }

        text.AppendLine().AppendLine("The application applies this choice through `Suggestions:Steps` in `appsettings.json`:").AppendLine();
        text.AppendLine("```json");
        text.AppendLine("\"Suggestions\": { \"ConfidenceThreshold\": " + SuggestionPolicySettings.DefaultThreshold.ToString("0.0", CultureInfo.InvariantCulture) + ", \"Steps\": { "
            + string.Join(", ", SuggestionEvaluator.Steps.Select(step => $"\"{step}\": \"{mixed[step]}\"")) + " } }");
        text.AppendLine("```").AppendLine();
    }

    /// <summary>Why a step's policy was chosen: it matched the most items, or it tied and relies less on the AI.</summary>
    private static string Rationale(StepPolicy chosen, Dictionary<StepPolicy, int> matched)
    {
        var tied = PolicyOrder.Where(policy => policy != chosen && matched[policy] == matched[chosen]).Select(PolicyName).ToList();
        if (tied.Count == 0)
        {
            var next = PolicyOrder.Where(policy => policy != chosen).MaxBy(policy => matched[policy]);
            return $"It matches {matched[chosen] - matched[next]} more item(s) than the next best option ({PolicyName(next)}).";
        }

        var reason = chosen == StepPolicy.RulesOnly
            ? "it needs no model call, sends no data and gives the same answer every time"
            : "specific rule results stay deterministic and explainable, and the AI only replaces default answers";
        return $"It ties with {string.Join(" and ", tied)} and wins the tie because {reason}.";
    }

    private static void AppendModelRecommendation(StringBuilder text, IReadOnlyList<SampleResult> results)
    {
        text.AppendLine("## Model for the Build path").AppendLine();
        var paired = results.Where(result => Score(result, OpusFullLabel) is not null && Score(result, SonnetFullLabel) is not null).ToList();
        if (paired.Count == 0)
        {
            text.AppendLine("Needs both Opus and Sonnet full-data suggestions for at least one sample.").AppendLine();
            return;
        }

        var opus = Share(paired, OpusFullLabel);
        var sonnet = Share(paired, SonnetFullLabel);
        var keepOpus = opus - sonnet > OpusMarginPoints;
        var samples = string.Join(", ", paired.Select(result => result.SampleId));
        var missing = results.Where(result => !paired.Contains(result)).Select(result => result.SampleId).ToList();
        var items = paired.Sum(result => Score(result, OpusFullLabel)!.Total);
        text.Append(CultureInfo.InvariantCulture, $"AI-only match rate on the samples both models ran ({samples}; {items} items): Opus {opus:0.0}%, Sonnet {sonnet:0.0}%, a difference of {opus - sonnet:0.0} points. ");
        text.Append(CultureInfo.InvariantCulture, $"Rule: Opus stays the default only when it is more than {OpusMarginPoints:0} points better than Sonnet; with this many items a difference of a few items can be chance, and Sonnet costs half. ");
        text.Append(keepOpus
            ? $"Decision: **{SampleContext.DefaultModel}** stays the default for the Build path."
            : $"Decision: **{SonnetModel}** becomes the default for the Build path; {SampleContext.DefaultModel} remains available as an option (the model choice in the AI panel, or `Llm:Model`).");
        text.AppendLine(missing.Count == 0 ? string.Empty : $" Not compared: {string.Join(", ", missing)} (no Sonnet suggestions).").AppendLine();
    }

    private static StepScore? Score(SampleResult result, string label) =>
        result.Columns.Where(column => column.Label == label).Select(column => column.Score.Total).FirstOrDefault();

    private static double Share(IReadOnlyList<SampleResult> results, string label)
    {
        var scores = results.Select(result => Score(result, label)!).ToList();
        return PercentScale * scores.Sum(score => score.Matched) / scores.Sum(score => score.Total);
    }

    private static string Cell(int matched, int total) => $"{matched}/{total}";

    private static string StepName(GuidedStepKind step) => step switch
    {
        GuidedStepKind.ClassifyTables => "1. Classify tables",
        GuidedStepKind.NameConcepts => "2. Name concepts",
        GuidedStepKind.DefineRelationships => "3. Relationships (exact)",
        _ => step.ToString(),
    };

    private static string PolicyName(StepPolicy policy) => policy switch
    {
        StepPolicy.LlmFirst => "LLM-first",
        StepPolicy.RuleFirst => "Rule-first",
        _ => "Rules only",
    };

    private sealed record SampleResult(string SampleId, List<(string Label, ColumnScore Score)> Columns, Dictionary<StepPolicy, ColumnScore> Policies, List<string> Notes);
}
