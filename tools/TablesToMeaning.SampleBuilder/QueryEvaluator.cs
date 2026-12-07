using System.Globalization;
using System.Text;
using System.Text.Json;
using TablesToMeaning.Application.Llm;
using TablesToMeaning.Application.Querying;
using TablesToMeaning.Infrastructure.Llm;
using TablesToMeaning.Infrastructure.Serialization;
using TablesToMeaning.Infrastructure.Sqlite;

namespace TablesToMeaning.SampleBuilder;

/// <summary>
/// Writes <c>docs/query-evaluation.md</c>, the ablation table: stored traces with the ontology versus schema-only,
/// checked against the gold queries of <c>questions.json</c>, compared with the predictions written before the
/// second-round questions ran. Runs made with an earlier prompt version are kept as the first measurement. The
/// hand-written findings between the findings markers survive regeneration. Reads files only; never calls a model.
/// </summary>
internal static class QueryEvaluator
{
    private const string FindingsStart = "<!-- findings:start -->";
    private const string FindingsEnd = "<!-- findings:end -->";
    private const int MajorityFactor = 2;
    private const string RightMark = "✓";
    private const string WrongMark = "✗";
    private const string Missing = "–";

    public static async Task<int> RunAsync(string repositoryRoot, CommandLine command, CancellationToken cancellationToken)
    {
        var ids = command.Value("--samples")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            ?? [.. Directory.EnumerateDirectories(Path.Combine(repositoryRoot, "samples")).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];
        var samples = new List<SampleResult>();
        foreach (var id in ids.Where(id => File.Exists(Path.Combine(repositoryRoot, "samples", id, "questions.json"))))
        {
            samples.Add(await EvaluateAsync(repositoryRoot, id, cancellationToken));
        }

        var path = Path.Combine(repositoryRoot, "docs", "query-evaluation.md");
        var previous = File.Exists(path) ? await File.ReadAllTextAsync(path, cancellationToken) : string.Empty;
        var predictions = PredictionRecord.Extract(previous);
        var record = predictions is null ? null : predictions + "\n\n" + await PredictionRecord.CheckAsync(repositoryRoot, predictions, cancellationToken);
        await File.WriteAllTextAsync(path, Report(samples, Findings(previous), record), cancellationToken);
        Console.WriteLine($"wrote     {path}");
        return ExitCodes.Success;
    }

    private static async Task<SampleResult> EvaluateAsync(string repositoryRoot, string sampleId, CancellationToken cancellationToken)
    {
        var (sample, world, questions) = await QueryPrecomputer.LoadAsync(repositoryRoot, sampleId, cancellationToken);
        var answering = new QuestionAnsweringService(new SqliteGuardedExecutor(), Application.KnowledgeGraph.SqlGuardSettings.Default);
        var gold = new GoldAnswers();
        var runs = new List<ModelResult>();
        var folder = Path.Combine(sample.PrecomputedFolder, "evaluation");
        IEnumerable<string> files = Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "queries.*.json").Order(StringComparer.Ordinal) : [];
        foreach (var file in files)
        {
            var run = JsonSerializer.Deserialize<QueryEvaluationRun>(await File.ReadAllTextAsync(file, cancellationToken), JsonDefaults.Options);
            if (run is null || run.DatabaseChecksum != sample.Checksum)
            {
                Console.WriteLine($"skipped   {file} (another database)");
                continue;
            }

            var verdicts = new List<Verdict>();
            foreach (var item in run.Items)
            {
                if (questions.Find(item.QuestionId) is { } question)
                {
                    var verdict = await gold.VerdictAsync(answering, world, sampleId, question, item.Trace, cancellationToken);
                    verdicts.Add(new Verdict(item, verdict.Correct));
                }
            }

            runs.Add(new ModelResult(run.Model, run.PromptVersion, run.Repeats, verdicts));
        }

        return new SampleResult(sampleId, questions, runs);
    }

    /// <summary>The hand-written findings of the previous report, markers included.</summary>
    private static string? Findings(string report)
    {
        var start = report.IndexOf(FindingsStart, StringComparison.Ordinal);
        var end = report.IndexOf(FindingsEnd, StringComparison.Ordinal);
        return start >= 0 && end > start ? report[start..(end + FindingsEnd.Length)] : null;
    }

    private static string Report(List<SampleResult> samples, string? findings, string? predictions)
    {
        var builder = new StringBuilder();
        AppendIntroduction(builder);
        if (predictions is not null)
        {
            builder.Append(predictions).Append("\n\n");
        }

        var current = samples.Where(sample => sample.Current.Count > 0).ToList();
        if (current.Count == 0 && samples.All(sample => sample.Earlier.Count == 0))
        {
            builder.Append("No stored traces yet. Run `scripts/precompute-queries.sh` (it calls the model and costs money) and then this command.\n");
            return builder.ToString();
        }

        AppendPrecision(builder, samples);
        AppendSummary(builder, current);
        AppendPredictions(builder, current);
        foreach (var sample in current)
        {
            AppendQuestions(builder, sample);
        }

        AppendRefusals(builder, current);
        AppendEarlierMeasurements(builder, samples);
        builder.Append("## Findings\n\n")
            .Append(findings ?? $"{FindingsStart}\n_Written after the results have been read._\n{FindingsEnd}")
            .Append("\n\n");
        AppendAcceptance(builder, current);
        AppendUsage(builder, samples);
        return builder.ToString();
    }

    private static void AppendIntroduction(StringBuilder builder) => builder.Append(CultureInfo.InvariantCulture, $"""
        # Query evaluation (ablation)

        Generated by `dotnet run --project tools/TablesToMeaning.SampleBuilder -- evaluate-queries` (prompt version `{QueryPromptBuilder.Version}`). It reads the stored traces and never calls a model.

        ## How it is measured

        - **With the ontology:** the model links the question to ontology elements, the coverage check refuses questions the ontology does not cover, the path planner finds the joins, and the model writes one SELECT with only the relevant concepts, columns, relationships, paths, certified metrics (as macros, with their certified joins), values of short lists and walkthrough notes.
        - **Schema only:** the same model writes the SELECT from the database's CREATE TABLE statements (declared foreign keys included, no sample values, no ontology).
        - Both conditions use the walkthrough's decisions, the same answer schema, the same SQL guard and the same two repair rounds.
        - A run is correct when its result matches the gold query's: every gold column matches a column of the result, rows match as a multiset, numbers within 1e-4 relative or 0.005 absolute.
        - Per question the result is **ontology wins** (only the ontology condition is right), **schema wins** (only schema-only is right) or **no difference** (both right or both wrong). With more than one run per question, a condition is right when a majority of its runs is.
        - Questions the ontology does not cover must be refused. They are a separate finding and not part of the comparison.
        - M5's criterion: the difference is measured, compared with the predictions and reported honestly. There is no pass mark.

        ## How to read the results

        The gold queries contain the walkthrough's business definitions: what revenue includes, what "on time" means, which status code means maintenance, that a reporting line is a chain. The ontology condition has access to these definitions, because the user certified them in steps 1–4; the schema-only condition does not. The measured difference therefore shows the value of having the business definitions available to the model, not how clever the model is.

        ## Why there are two rounds of questions

        The first measurement (below, prompt version `m5-v1`) used only the round-1 questions. Most of them state their business definition themselves ("net revenue", "directly or indirectly", "in maintenance"), and the model also read the readable lookup tables, so both conditions answered almost all of them. The round-2 questions were added **after** that measurement, because of it: they are worded the way a user would ask, without the definition, and each has a prediction written before it ran. The first measurement also showed two defects in the ontology condition (a metric's joins were missing from the prompt; a state on a column, "still open", was refused as a missing concept). Both were fixed before the second measurement (`m5-v2`), so round-1 results differ from the first measurement.

        ## Why there is a third measurement

        The second measurement (`m5-v2`) showed one more defect in the ontology condition: when two concepts are joined by several equally short paths (a flight leg reaches an airline through its scheduled flight, its aircraft or its crew), the prompt named only the first and said there were others, and the trace showed that first path whatever the query did. In the current version (`{QueryPromptBuilder.Version}`) the prompt lists every equally short path with its joins and the concepts on each, the model chooses by the question's meaning, and the trace shows the path whose tables the query reads. All questions were measured again once with this prompt; earlier versions are kept below.


        """);

    /// <summary>States how certain the numbers are: with one run per question, one lucky or unlucky answer changes a row.</summary>
    private static void AppendPrecision(StringBuilder builder, List<SampleResult> samples)
    {
        var runs = samples.SelectMany(sample => sample.Runs).ToList();
        if (runs.Count > 0 && runs.All(run => run.Repeats == 1))
        {
            builder.Append("> **Single run.** Each question was answered once per condition, to keep the cost low. Model answers vary from run to run, so a single run can be right or wrong by chance: a difference of one question between the conditions may be noise, and these numbers are less certain than repeated runs would make them. Read the per-question results, not only the totals.\n\n");
        }
    }

    private static void AppendSummary(StringBuilder builder, List<SampleResult> samples)
    {
        if (samples.Count == 0)
        {
            return;
        }

        builder.Append("## Summary\n\n| Sample | Questions | Model | Runs per question | With ontology | Schema only | Ontology wins | No difference | Schema wins |\n|---|---|---|---:|---:|---:|---:|---:|---:|\n");
        foreach (var sample in samples)
        {
            foreach (var run in sample.Current)
            {
                foreach (var round in sample.Rounds)
                {
                    var ids = sample.AnswerIds(round);
                    var outcomes = ids.Select(run.Outcome).ToList();
                    builder.Append(CultureInfo.InvariantCulture,
                        $"| {sample.Id} | round {round} | {run.Model} | {run.Repeats} | {run.Right(ids, QueryCondition.Ontology)}/{ids.Count} | {run.Right(ids, QueryCondition.SchemaOnly)}/{ids.Count} | {Count(outcomes, QueryPrediction.OntologyWins)} | {Count(outcomes, QueryPrediction.NoDifference)} | {Count(outcomes, QueryPrediction.SchemaWins)} |\n");
                }
            }
        }

        builder.Append('\n');
    }

    private static void AppendPredictions(StringBuilder builder, List<SampleResult> samples)
    {
        var rows = samples.SelectMany(sample => sample.Current.SelectMany(run => sample.Questions.Questions
            .Where(question => question.Prediction is not null && run.Has(question.Id))
            .Select(question => (Question: question, Result: run.Outcome(question.Id))))).ToList();
        if (rows.Count == 0)
        {
            return;
        }

        builder.Append("## Predictions and results (round 2)\n\n| Question | Prediction | Result | Prediction held |\n|---|---|---|---|\n");
        foreach (var (question, result) in rows)
        {
            builder.Append(CultureInfo.InvariantCulture, $"| {question.Id}. {question.Question} | {Words(question.Prediction!.Value)} | {Words(result)} | {(question.Prediction == result ? "yes" : "no")} |\n");
        }

        builder.Append(CultureInfo.InvariantCulture, $"\nPredictions held: {rows.Count(row => row.Question.Prediction == row.Result)} of {rows.Count}. The reason behind each prediction is in `questions.json` (`predictionReason`).\n\n");
    }

    private static void AppendQuestions(StringBuilder builder, SampleResult sample)
    {
        builder.Append(CultureInfo.InvariantCulture, $"## {sample.Id}\n\n| Question | Round |");
        foreach (var model in sample.Current.Select(run => run.Model))
        {
            builder.Append(CultureInfo.InvariantCulture, $" {model}: ontology | {model}: schema only | Result |");
        }

        builder.Append("\n|---|---:|").Append(string.Concat(Enumerable.Repeat("---|---|---|", sample.Current.Count))).Append('\n');
        foreach (var question in sample.Questions.Questions.Where(question => question.Expect == QuestionExpectation.Answer))
        {
            builder.Append(CultureInfo.InvariantCulture, $"| {question.Id}. {question.Question} | {question.Round} |");
            foreach (var run in sample.Current)
            {
                var result = run.Has(question.Id) ? Words(run.Outcome(question.Id)) : Missing;
                builder.Append(CultureInfo.InvariantCulture, $" {run.Marks(question.Id, QueryCondition.Ontology)} | {run.Marks(question.Id, QueryCondition.SchemaOnly)} | {result} |");
            }

            builder.Append('\n');
        }

        builder.Append('\n');
    }

    private static void AppendRefusals(StringBuilder builder, List<SampleResult> samples)
    {
        if (samples.Count == 0)
        {
            return;
        }

        builder.Append("## Questions outside the ontology (separate finding)\n\nThe right answer is a refusal. Schema-only has no coverage check, so it writes a query whatever the question.\n\n| Question | Refused with the ontology | Refused schema only |\n|---|---|---|\n");
        foreach (var sample in samples)
        {
            foreach (var run in sample.Current)
            {
                foreach (var question in sample.Questions.Questions.Where(question => question.Expect == QuestionExpectation.Refuse))
                {
                    builder.Append(CultureInfo.InvariantCulture, $"| {sample.Id} {question.Id}. {question.Question} | {run.Marks(question.Id, QueryCondition.Ontology)} | {run.Marks(question.Id, QueryCondition.SchemaOnly)} |\n");
                }
            }
        }

        builder.Append('\n');
    }

    /// <summary>One section per earlier prompt version, oldest first, so each measurement stays readable.</summary>
    private static void AppendEarlierMeasurements(StringBuilder builder, List<SampleResult> samples)
    {
        var versions = samples.SelectMany(sample => sample.Earlier).Select(run => run.PromptVersion).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        foreach (var version in versions)
        {
            builder.Append(CultureInfo.InvariantCulture, $"## {EarlierTitle(version)}\n\n| Question | Prompt | With ontology | Schema only | Result |\n|---|---|---|---|---|\n");
            foreach (var sample in samples)
            {
                foreach (var run in sample.Earlier.Where(run => run.PromptVersion == version))
                {
                    foreach (var question in sample.Questions.Questions.Where(question => run.Has(question.Id)))
                    {
                        var result = question.Expect == QuestionExpectation.Answer ? Words(run.Outcome(question.Id)) : "should be refused";
                        builder.Append(CultureInfo.InvariantCulture, $"| {sample.Id} {question.Id}. {question.Question} | {run.PromptVersion} | {run.Marks(question.Id, QueryCondition.Ontology)} | {run.Marks(question.Id, QueryCondition.SchemaOnly)} | {result} |\n");
                    }
                }
            }

            builder.Append('\n');
        }
    }

    private static string EarlierTitle(string version) => version switch
    {
        "m5-v1" => "First measurement (m5-v1: round 1 only, before the fixes)",
        "m5-v2" => "Second measurement (m5-v2: before every equally short path was in the prompt)",
        _ => $"Earlier measurement ({version})",
    };

    private static void AppendAcceptance(StringBuilder builder, List<SampleResult> samples)
    {
        builder.Append("## Acceptance\n\nM5's criterion is that the difference is measured, compared with the predictions and reported honestly; this report does that. The numbers (questions right with the ontology minus schema only):\n\n");
        foreach (var sample in samples)
        {
            foreach (var run in sample.Current)
            {
                var parts = sample.Rounds.Select(round =>
                {
                    var ids = sample.AnswerIds(round);
                    var difference = run.Right(ids, QueryCondition.Ontology) - run.Right(ids, QueryCondition.SchemaOnly);
                    return string.Create(CultureInfo.InvariantCulture, $"round {round} {difference:+0;-0;0}");
                });
                builder.Append(CultureInfo.InvariantCulture, $"- **{sample.Id}** ({run.Model}): {string.Join(", ", parts)}.\n");
            }
        }

        builder.Append('\n');
    }

    private static void AppendUsage(StringBuilder builder, List<SampleResult> samples)
    {
        builder.Append("## Usage\n\n| Sample | Prompt | Model | Input tokens | Output tokens | Cost (USD) |\n|---|---|---|---:|---:|---:|\n");
        foreach (var sample in samples)
        {
            foreach (var run in sample.Runs.OrderBy(run => run.PromptVersion, StringComparer.Ordinal))
            {
                var info = ClaudeModels.Price(run.Model) is { } price ? new Application.Ports.LlmProviderInfo("Anthropic", run.Model, price.Input, price.Output) : null;
                var cost = LlmCostModel.Cost(info, run.InputTokens, run.OutputTokens);
                builder.Append(CultureInfo.InvariantCulture, $"| {sample.Id} | {run.PromptVersion} | {run.Model} | {run.InputTokens} | {run.OutputTokens} | {cost:0.00} |\n");
            }
        }
    }

    private static int Count(List<QueryPrediction> outcomes, QueryPrediction kind) => outcomes.Count(outcome => outcome == kind);

    private static string Words(QueryPrediction outcome) => outcome switch
    {
        QueryPrediction.OntologyWins => "ontology wins",
        QueryPrediction.SchemaWins => "schema wins",
        _ => "no difference",
    };

    private sealed record Verdict(QueryEvaluationItem Item, bool Correct);

    private sealed record SampleResult(string Id, SampleQuestions Questions, List<ModelResult> Runs)
    {
        public List<ModelResult> Current { get; } = [.. Runs.Where(run => run.PromptVersion == QueryPromptBuilder.Version)];

        public List<ModelResult> Earlier { get; } = [.. Runs.Where(run => run.PromptVersion != QueryPromptBuilder.Version)];

        public IReadOnlyList<int> Rounds { get; } = [.. Questions.Questions.Select(question => question.Round).Distinct().Order()];

        public IReadOnlyCollection<string> AnswerIds(int round) =>
            [.. Questions.Questions.Where(question => question.Expect == QuestionExpectation.Answer && question.Round == round).Select(question => question.Id)];
    }

    private sealed record ModelResult(string Model, string PromptVersion, int Repeats, List<Verdict> Verdicts)
    {
        public long InputTokens => Verdicts.Sum(verdict => verdict.Item.Trace.Usage?.InputTokens ?? 0);

        public long OutputTokens => Verdicts.Sum(verdict => verdict.Item.Trace.Usage?.OutputTokens ?? 0);

        public bool Has(string questionId) => Verdicts.Any(verdict => verdict.Item.QuestionId == questionId);

        /// <summary>Whether a majority of the question's runs in a condition is right.</summary>
        public bool IsRight(string questionId, QueryCondition condition)
        {
            var runs = Verdicts.Where(verdict => verdict.Item.QuestionId == questionId && verdict.Item.Condition == condition).ToList();
            return runs.Count > 0 && runs.Count(verdict => verdict.Correct) * MajorityFactor > runs.Count;
        }

        public int Right(IReadOnlyCollection<string> ids, QueryCondition condition) => ids.Count(id => IsRight(id, condition));

        public QueryPrediction Outcome(string questionId) => (IsRight(questionId, QueryCondition.Ontology), IsRight(questionId, QueryCondition.SchemaOnly)) switch
        {
            (true, false) => QueryPrediction.OntologyWins,
            (false, true) => QueryPrediction.SchemaWins,
            _ => QueryPrediction.NoDifference,
        };

        public string Marks(string questionId, QueryCondition condition)
        {
            var text = string.Concat(Verdicts.Where(verdict => verdict.Item.QuestionId == questionId && verdict.Item.Condition == condition)
                .OrderBy(verdict => verdict.Item.Repeat)
                .Select(verdict => verdict.Correct ? RightMark : WrongMark));
            return text.Length == 0 ? Missing : text;
        }
    }
}
