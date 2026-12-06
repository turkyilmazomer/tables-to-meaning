using System.Globalization;
using System.Text.Json;
using OntologyPlayground.Application.Guided;
using OntologyPlayground.Application.KnowledgeGraph;
using OntologyPlayground.Application.Llm;
using OntologyPlayground.Application.Ports;
using OntologyPlayground.Application.Querying;
using OntologyPlayground.Infrastructure.Llm;
using OntologyPlayground.Infrastructure.Samples;
using OntologyPlayground.Infrastructure.Sqlite;

namespace OntologyPlayground.SampleBuilder;

/// <summary>
/// Answers a sample's ready-made questions with a real model, with the ontology and schema-only, <c>--repeats</c> times,
/// following the walkthrough's decisions. Writes <c>precomputed/evaluation/queries.{model}.json</c>; for the default
/// model also <c>precomputed/queries.json</c> (the first repeat and the prepared Break it scenarios that need a model),
/// which the Explore path shows without calling a model. Refused in CI; refuses to start when the estimate is above
/// <c>--max-cost</c> and stops when the cost so far passes it.
/// </summary>
internal static class QueryPrecomputer
{
    /// <summary>The model whose traces the Explore path shows (the Build path's default).</summary>
    public const string DefaultModel = "claude-sonnet-5-5";

    private const decimal DefaultMaxCostUsd = 3m;
    private const string Effort = "medium";
    private const int EstimatedOutputTokensPerCall = 1500;
    private const int EstimatedOverheadTokensPerCall = 1500;
    private const decimal RepairAllowance = 1.3m;
    private const int CharactersPerToken = 4;

    public static async Task<int> RunAsync(string repositoryRoot, CommandLine command, CancellationToken cancellationToken)
    {
        RealLlmGuard.EnsureAllowed();
        var sampleId = command.Value("--sample") ?? throw new InvalidOperationException("Pass --sample <id>.");
        var model = command.Value("--model") ?? DefaultModel;
        var repeats = command.Value("--repeats") is { } repeatText ? int.Parse(repeatText, CultureInfo.InvariantCulture) : 1;
        var maxCost = command.Value("--max-cost") is { } costText ? decimal.Parse(costText, CultureInfo.InvariantCulture) : DefaultMaxCostUsd;
        var info = Info(model);

        var (sample, world, questions) = await LoadAsync(repositoryRoot, sampleId, cancellationToken);
        var scenarios = model == DefaultModel ? ModelScenarios(questions) : [];
        var estimate = Estimate(world, questions, repeats, scenarios.Count, info);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"estimate  {sampleId} {model} x{repeats}: about ${estimate:0.00} (limit ${maxCost:0.00})"));
        if (estimate > maxCost)
        {
            throw new InvalidOperationException($"Estimated cost ${estimate:0.00} is above --max-cost {maxCost:0.00}.");
        }

        if (command.DryRun)
        {
            Console.WriteLine("dry run   no model was called");
            return ExitCodes.Success;
        }

        var budget = new Budget(info, maxCost);
        var answering = new QuestionAnsweringService(new SqliteGuardedExecutor(), SqlGuardSettings.Default);
        using var client = new AnthropicClientScope(new AnthropicLlmClient(info, Effort, null));
        var items = await RunQuestionsAsync(answering, client.Client, world, questions, repeats, budget, cancellationToken);
        var run = new QueryEvaluationRun(QueryPromptBuilder.Version, model, sample.Checksum, repeats, DateTimeOffset.UtcNow, items);
        await WriteAsync(Path.Combine(sample.PrecomputedFolder, "evaluation", $"queries.{model}.json"), run, cancellationToken);

        if (model == DefaultModel)
        {
            var prepared = await RunScenariosAsync(answering, client.Client, world, questions, budget, cancellationToken);
            var shown = new PrecomputedQueries(QueryPromptBuilder.Version, model, sample.Checksum, run.GeneratedAt, Shown(items), prepared);
            await WriteAsync(Path.Combine(sample.PrecomputedFolder, FileQuestionCatalog.PrecomputedFileName), shown, cancellationToken);
        }

        Console.WriteLine($"usage     {budget.InputTokens} input, {budget.OutputTokens} output tokens");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"cost-usd  {budget.Cost:0.0000}"));
        return ExitCodes.Success;
    }

    /// <summary>The sample, the world of the walkthrough's decisions and the questions.</summary>
    public static async Task<(SampleContext Sample, QueryWorld World, SampleQuestions Questions)> LoadAsync(string repositoryRoot, string sampleId, CancellationToken cancellationToken)
    {
        var sample = await SampleContext.LoadAsync(repositoryRoot, sampleId, cancellationToken);
        var walkthrough = sample.ReadWalkthrough() ?? throw new InvalidOperationException($"{sampleId} has no walkthrough.");
        var questionsPath = Path.Combine(sample.Folder, FileQuestionCatalog.QuestionsFileName);
        var questions = File.Exists(questionsPath) ? FileQuestionCatalog.Parse(await File.ReadAllTextAsync(questionsPath, cancellationToken)) : null;
        if (questions is null)
        {
            throw new InvalidOperationException($"{sampleId} has no {FileQuestionCatalog.QuestionsFileName}.");
        }

        // The session schema of the Explore path: the AI-proposed references of the shipped suggestions that pass the
        // coverage check are part of it (aero's departure, arrival and base airports).
        var schema = sample.Schema;
        if (sample.ReadSuggestions(Domain.Suggestions.LlmDataPolicy.Full, SampleContext.DefaultModel) is { } suggestions)
        {
            (schema, _) = await LlmSchemaUpdater.ApplyAsync(schema, suggestions, sample.Database, new NameAndCoverageForeignKeyInferrer(), cancellationToken);
        }

        var state = WalkthroughDecisions.Follow(schema.Schema, walkthrough);
        var input = new QueryWorldInput(schema.Schema, state, sample.Database.Path, new Application.Pipeline.PipelineSettings(Application.Pipeline.PipelineSettings.DefaultBaseIri).NamespaceFor(sampleId), walkthrough.QualityNotes ?? []);
        var world = await QueryWorldBuilder.BuildAsync(new SqliteGuardedExecutor(), SqlGuardSettings.Default.Timeout, input, cancellationToken);
        return (sample, world, questions);
    }

    /// <summary>Scenarios whose questions need a model after the change (a change that is not only to metrics).</summary>
    public static IReadOnlyList<(BreakScenario Scenario, string QuestionId)> ModelScenarios(SampleQuestions questions) =>
        [.. questions.Scenarios
            .Where(scenario => scenario.Changes.Any(change => change.Step != Domain.Guided.GuidedStepKind.DefineMetrics))
            .SelectMany(scenario => scenario.QuestionIds.Select(questionId => (scenario, questionId)))];

    private static async Task<List<QueryEvaluationItem>> RunQuestionsAsync(
        QuestionAnsweringService answering, ILlmClient client, QueryWorld world, SampleQuestions questions, int repeats, Budget budget, CancellationToken cancellationToken)
    {
        var items = new List<QueryEvaluationItem>();
        for (var repeat = 1; repeat <= repeats; repeat++)
        {
            foreach (var question in questions.Questions)
            {
                foreach (var condition in Enum.GetValues<QueryCondition>())
                {
                    var trace = await answering.AnswerAsync(world, question.Question, condition, client, cancellationToken);
                    budget.Add(trace);
                    items.Add(new QueryEvaluationItem(question.Id, repeat, condition, trace));
                    Console.WriteLine($"question  {repeat}/{repeats} {question.Id} {condition}: {trace.Outcome} ({trace.Usage?.Calls ?? 0} calls)");
                }
            }
        }

        return items;
    }

    private static async Task<List<PrecomputedScenario>> RunScenariosAsync(
        QuestionAnsweringService answering, ILlmClient client, QueryWorld world, SampleQuestions questions, Budget budget, CancellationToken cancellationToken)
    {
        var prepared = new List<PrecomputedScenario>();
        foreach (var (scenario, questionId) in ModelScenarios(questions))
        {
            var (state, _, error) = BreakItService.ApplyChanges(world, scenario.Changes);
            var question = questions.Find(questionId);
            if (state is null || question is null)
            {
                throw new InvalidOperationException($"Scenario {scenario.Id} is not valid: {error ?? $"unknown question {questionId}"}");
            }

            var input = new QueryWorldInput(world.Schema, state, world.DatabasePath, world.Ontology.BaseIri, world.QualityNotes);
            var broken = await QueryWorldBuilder.BuildAsync(new SqliteGuardedExecutor(), SqlGuardSettings.Default.Timeout, input, cancellationToken);
            var trace = await answering.AnswerAsync(broken, question.Question, QueryCondition.Ontology, client, cancellationToken);
            budget.Add(trace);
            prepared.Add(new PrecomputedScenario(scenario.Id, questionId, trace));
            Console.WriteLine($"scenario  {scenario.Id} {questionId}: {trace.Outcome}");
        }

        return prepared;
    }

    private static List<PrecomputedQuestion> Shown(List<QueryEvaluationItem> items) =>
        [.. items.Where(item => item.Repeat == 1)
            .GroupBy(item => item.QuestionId)
            .Select(group => new PrecomputedQuestion(
                group.Key,
                group.Single(item => item.Condition == QueryCondition.Ontology).Trace,
                group.Single(item => item.Condition == QueryCondition.SchemaOnly).Trace))];

    /// <summary>Estimated cost: two calls with the ontology and one schema-only per run, plus repairs, plus scenarios.</summary>
    private static decimal Estimate(QueryWorld world, SampleQuestions questions, int repeats, int scenarios, LlmProviderInfo info)
    {
        var linkTokens = (QueryPromptBuilder.LinkSystem.Length + QueryPromptBuilder.LinkMessage(world, string.Empty).Length) / CharactersPerToken;
        var schemaTokens = (QueryPromptBuilder.SchemaOnlySqlSystem.Length + QueryPromptBuilder.SchemaOnlySqlMessage(world.Schema, string.Empty).Length) / CharactersPerToken;
        var sqlTokens = schemaTokens;
        var perQuestion = linkTokens + sqlTokens + schemaTokens + (3 * EstimatedOverheadTokensPerCall);
        var runs = (questions.Questions.Count * repeats) + scenarios;
        var input = (long)(perQuestion * runs * RepairAllowance);
        var output = (long)(3 * EstimatedOutputTokensPerCall * runs * RepairAllowance);
        return LlmCostModel.Cost(info, input, output);
    }

    private static LlmProviderInfo Info(string model)
    {
        var price = ClaudeModels.Price(model) ?? throw new InvalidOperationException($"No prices known for {model}; add it to {nameof(ClaudeModels)}.");
        return new LlmProviderInfo("Anthropic", model, price.Input, price.Output);
    }

    private static async Task WriteAsync<T>(string path, T value, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(value, SampleContext.IndentedJson) + "\n", cancellationToken);
        Console.WriteLine($"wrote     {path}");
    }

    /// <summary>Adds up the tokens and stops the run when the cost passes the limit.</summary>
    private sealed class Budget(LlmProviderInfo info, decimal limit)
    {
        public long InputTokens { get; private set; }

        public long OutputTokens { get; private set; }

        public decimal Cost => LlmCostModel.Cost(info, InputTokens, OutputTokens);

        public void Add(QueryTrace trace)
        {
            InputTokens += trace.Usage?.InputTokens ?? 0;
            OutputTokens += trace.Usage?.OutputTokens ?? 0;
            if (Cost > limit)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Stopped: ${Cost:0.00} spent, above --max-cost {limit:0.00}. Nothing was written for this run."));
            }
        }
    }

    /// <summary>Disposes the client when it is disposable.</summary>
    private sealed class AnthropicClientScope(ILlmClient client) : IDisposable
    {
        public ILlmClient Client { get; } = client;

        public void Dispose() => (Client as IDisposable)?.Dispose();
    }
}
