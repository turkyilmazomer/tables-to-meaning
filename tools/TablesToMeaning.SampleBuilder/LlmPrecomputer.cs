using System.Globalization;
using System.Text.Json;
using TablesToMeaning.Application.Llm;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Suggestions;
using TablesToMeaning.Infrastructure.Llm;

namespace TablesToMeaning.SampleBuilder;

/// <summary>
/// Runs a real model over a sample and stores the suggestions under <c>samples/{id}/precomputed/</c>. Refuses in CI,
/// and refuses to start when the estimated cost is above <c>--max-cost</c>. <c>--provider ollama</c> runs a local
/// model for the functional check; its output is stored as <see cref="LocalModelKey"/> for evaluation only.
/// </summary>
internal static class LlmPrecomputer
{
    /// <summary>File key of the local-model functional check (the model that answered is recorded inside the file).</summary>
    public const string LocalModelKey = "local";

    private const string DefaultOllamaModel = "qwen3:8b";
    private const decimal DefaultMaxCostUsd = 5m;
    private const string Effort = "medium";

    public static async Task<int> RunAsync(string repositoryRoot, CommandLine command, CancellationToken cancellationToken)
    {
        RealLlmGuard.EnsureAllowed();
        var sampleId = command.Value("--sample") ?? throw new InvalidOperationException("Pass --sample <id>.");
        var policy = ParsePolicy(command.Value("--data-policy"));
        var target = SelectTarget(command);
        var maxCost = command.Value("--max-cost") is { } text ? decimal.Parse(text, CultureInfo.InvariantCulture) : DefaultMaxCostUsd;

        var sample = await SampleContext.LoadAsync(repositoryRoot, sampleId, cancellationToken);
        var estimate = Estimate(sample, policy, target.Info);
        Console.WriteLine($"estimate  {sampleId} {policy} {target.Info.Model}: about ${estimate:0.00} (limit ${maxCost:0.00})");
        if (estimate > maxCost)
        {
            throw new InvalidOperationException($"Estimated cost ${estimate:0.00} is above --max-cost {maxCost:0.00}.");
        }

        var set = await GenerateAsync(sample, policy, target, cancellationToken);
        var path = sample.SuggestionPath(policy, target.FileKey);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(set, SampleContext.IndentedJson) + "\n", cancellationToken);

        var cost = LlmCostModel.Cost(target.Info, set.Run.InputTokens, set.Run.OutputTokens);
        Console.WriteLine($"wrote     {path}");
        Console.WriteLine($"usage     {set.Run.InputTokens} input, {set.Run.OutputTokens} output tokens; served by {string.Join(", ", set.Run.ServedModels)}");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"cost-usd  {cost:0.0000}"));
        return ExitCodes.Success;
    }

    public static LlmDataPolicy ParsePolicy(string? value) => value switch
    {
        null or "full" => LlmDataPolicy.Full,
        "schema-only" => LlmDataPolicy.SchemaOnly,
        _ => throw new InvalidOperationException("--data-policy must be full or schema-only."),
    };

    private static Target SelectTarget(CommandLine command) => command.Value("--provider") switch
    {
        null or "anthropic" => Anthropic(command.Value("--model") ?? SampleContext.DefaultModel),
        "ollama" => Ollama(command.Value("--model") ?? DefaultOllamaModel, command.Value("--endpoint") ?? OllamaChatClients.DefaultEndpoint),
        _ => throw new InvalidOperationException("--provider must be anthropic or ollama."),
    };

    private static async Task<LlmSuggestionSet> GenerateAsync(SampleContext sample, LlmDataPolicy policy, Target target, CancellationToken cancellationToken)
    {
        var client = target.Create();
        try
        {
            return await new LlmSuggestionService(TimeProvider.System).GenerateAsync(sample.Schema, policy, client, sample.Checksum, Report, cancellationToken);
        }
        finally
        {
            (client as IDisposable)?.Dispose();
        }
    }

    private static Target Anthropic(string model)
    {
        var price = ClaudeModels.Price(model)
            ?? throw new InvalidOperationException($"No prices known for {model}; add it to {nameof(ClaudeModels)}.");
        var info = new LlmProviderInfo("Anthropic", model, price.Input, price.Output);
        return new Target(info, model, () => new AnthropicLlmClient(info, Effort, null));
    }

    private static Target Ollama(string model, string endpoint)
    {
        var info = new LlmProviderInfo("Ollama", model, 0, 0);
        return new Target(info, LocalModelKey, () => new ChatClientLlmClient(info, OllamaChatClients.Create(endpoint, model)));
    }

    private static decimal Estimate(SampleContext sample, LlmDataPolicy policy, LlmProviderInfo info)
    {
        var tables = LlmSuggestionService.Preview(sample.Schema, policy);
        return LlmCostModel.Cost(info, tables.Sum(table => LlmCostModel.InputTokensForTable(table.User)), (long)tables.Count * LlmCostModel.OutputTokensPerTable);
    }

    private static Task Report(LlmProgress progress)
    {
        var errors = progress.Errors == 0 ? string.Empty : $" ({progress.Errors} problems left, dropped)";
        Console.WriteLine($"table     {progress.Done}/{progress.Total} {progress.Table} by {progress.ServedModel}{errors}");
        return Task.CompletedTask;
    }

    /// <summary>A provider and model to run, the key its output file is stored under, and how to create its client.</summary>
    private sealed record Target(LlmProviderInfo Info, string FileKey, Func<ILlmClient> Create);
}
