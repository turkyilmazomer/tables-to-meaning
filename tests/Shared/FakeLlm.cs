using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TablesToMeaning.Application.Ports;

namespace TablesToMeaning.Tests.Shared;

/// <summary>
/// A language model stand-in for tests: no network. By default it reads the table, its columns and its references from
/// the prompt and answers with a valid, generic proposal (concept, the table name as label, one functional relationship
/// per reference). <see cref="Script"/> overrides answers per table and round; <see cref="Refuse"/> makes it decline.
/// </summary>
internal sealed partial class FakeLlmClient : ILlmClient
{
    public const string Model = "fake-model";

    private readonly ConcurrentQueue<LlmRequest> _requests = new();

    public LlmProviderInfo Info { get; init; } = new("fake", Model, 1m, 2m);

    /// <summary>Returns the JSON for a call, or null for the generic answer.</summary>
    public Func<FakeLlmCall, string?>? Script { get; init; }

    /// <summary>Returns the model that "served" a table (simulates server-side fallback).</summary>
    public Func<string, string>? ServedModel { get; init; }

    /// <summary>Tables the model declines to answer.</summary>
    public IReadOnlySet<string> Refuse { get; init; } = new HashSet<string>();

    public IReadOnlyList<LlmRequest> Requests => [.. _requests];

    public Task<LlmCompletion> CompleteJsonAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _requests.Enqueue(request);
        var prompt = request.Messages[0].Text;
        var table = WebUtility.HtmlDecode(TableName().Match(prompt).Groups[1].Value);
        var served = ServedModel?.Invoke(table) ?? Model;
        if (Refuse.Contains(table))
        {
            return Task.FromResult(new LlmCompletion(string.Empty, served, 10, 0, "cyber"));
        }

        var round = request.Messages.Count / 2;
        var json = Script?.Invoke(new FakeLlmCall(table, round, prompt)) ?? GenericAnswer(prompt, table);
        return Task.FromResult(new LlmCompletion(json, served, prompt.Length / 4, json.Length / 4));
    }

    /// <summary>The generic answer for a call, changed by <paramref name="change"/>.</summary>
    public static string Changed(FakeLlmCall call, Action<JsonObject> change)
    {
        var answer = JsonNode.Parse(GenericAnswer(call.Prompt, call.Table))!.AsObject();
        change(answer);
        return answer.ToJsonString();
    }

    /// <summary>A valid answer derived from the prompt alone.</summary>
    public static string GenericAnswer(string prompt, string table)
    {
        var columns = Section(prompt, "columns").Select(line => line.Split(' ')[0]);
        var references = Section(prompt, "references").Select(line => line.Split(" -> "));
        var answer = new JsonObject
        {
            ["role"] = new JsonObject { ["value"] = "concept", ["confidence"] = 0.8, ["rationale"] = "Has its own attributes.", ["evidence"] = new JsonArray() },
            ["name"] = new JsonObject
            {
                ["label"] = $"{table} Label",
                ["description"] = $"A {table}.",
                ["synonyms"] = new JsonArray(),
                ["confidence"] = 0.8,
                ["rationale"] = "From the table name.",
                ["evidence"] = new JsonArray(new JsonObject { ["source"] = "name", ["ref"] = table }),
            },
            ["columns"] = new JsonArray([.. columns.Select(column => (JsonNode)new JsonObject { ["column"] = column, ["label"] = $"{column} label", ["confidence"] = 0.7 })]),
            ["relationships"] = new JsonArray([.. references.Select(parts => (JsonNode)Relationship(table, parts[0], parts[1]))]),
            ["candidateReferences"] = new JsonArray(),
        };
        return answer.ToJsonString();
    }

    private static JsonObject Relationship(string table, string target, string reference)
    {
        var targetTable = reference.Split('.')[0];
        var self = string.Equals(targetTable, table, StringComparison.OrdinalIgnoreCase);
        return new JsonObject
        {
            ["target"] = target,
            ["name"] = self ? "reportsTo" : "has" + targetTable,
            ["direction"] = "forward",
            ["characteristics"] = self ? new JsonArray() : new JsonArray("functional"),
            ["inferChain"] = self,
            ["inverse"] = null,
            ["confidence"] = 0.8,
            ["rationale"] = "The column references the target key.",
            ["evidence"] = new JsonArray(new JsonObject { ["source"] = "foreignKey", ["ref"] = target }),
        };
    }

    private static IEnumerable<string> Section(string prompt, string element)
    {
        var start = prompt.IndexOf($"<{element}>\n", StringComparison.Ordinal);
        if (start < 0)
        {
            return [];
        }

        var bodyStart = start + element.Length + 3;
        var end = prompt.IndexOf($"</{element}>", bodyStart, StringComparison.Ordinal);
        return prompt[bodyStart..end].Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(WebUtility.HtmlDecode).Select(line => line!);
    }

    [GeneratedRegex("<table name=\"([^\"]+)\"")]
    private static partial Regex TableName();
}

/// <summary>One call to the fake model.</summary>
/// <param name="Table">Table in the prompt.</param>
/// <param name="Round">0 for the first answer, then one per repair round.</param>
/// <param name="Prompt">The first user message.</param>
internal sealed record FakeLlmCall(string Table, int Round, string Prompt);

/// <summary>Hands out a <see cref="FakeLlmClient"/> (or nothing) and records the keys and models requested.</summary>
internal sealed class FakeLlmClientFactory(FakeLlmClient? configured, FakeLlmClient? withUserKey = null, IReadOnlyList<LlmProviderInfo>? models = null) : ILlmClientFactory
{
    private readonly ConcurrentQueue<string?> _keys = new();
    private readonly ConcurrentQueue<string?> _models = new();

    public LlmProviderInfo? Configured => configured?.Info;

    public IReadOnlyList<LlmProviderInfo> Models { get; } = models ?? (configured is null ? [] : [configured.Info]);

    public IReadOnlyList<string?> Keys => [.. _keys];

    public IReadOnlyList<string?> RequestedModels => [.. _models];

    public ILlmClient? Create(string? userApiKey, string? model)
    {
        _keys.Enqueue(userApiKey);
        _models.Enqueue(model);
        return string.IsNullOrEmpty(userApiKey) ? configured : withUserKey ?? configured;
    }
}
