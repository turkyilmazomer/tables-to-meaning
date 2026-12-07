using System.Net;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;
using System.Text.Json.Nodes;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Api.IntegrationTests;

/// <summary>Drives the guided API for one session.</summary>
internal sealed class GuidedClient(HttpClient client, string sessionId)
{
    public static readonly string[] Steps = ["classifyTables", "nameConcepts", "defineRelationships", "defineMetrics"];

    private static readonly string[] AnswerMembers = ["role", "name", "relationship", "metric"];

    public string SessionId { get; } = sessionId;

    public static async Task<GuidedClient> StartAsync(HttpClient client, string sampleId, CancellationToken cancellationToken)
    {
        using var created = await client.PostAsJsonAsync(new Uri("/api/sessions", UriKind.Relative), new { sampleId }, cancellationToken);
        var sessionId = (await created.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("sessionId").GetString()!;
        return await WaitAsync(client, sessionId, cancellationToken);
    }

    /// <summary>Waits until the session's pipeline has finished.</summary>
    public static async Task<GuidedClient> WaitAsync(HttpClient client, string sessionId, CancellationToken cancellationToken)
    {
        await using var stream = await client.GetStreamAsync(new Uri($"/api/sessions/{sessionId}/events", UriKind.Relative), cancellationToken);
        await foreach (var item in SseParser.Create(stream).EnumerateAsync(cancellationToken))
        {
            if (item.EventType is "pipeline.completed" or "stage.failed")
            {
                break;
            }
        }

        return new GuidedClient(client, sessionId);
    }

    /// <summary>The sample's walkthrough answers by step index and target.</summary>
    public static Dictionary<(int Step, string Target), JsonNode> WalkthroughAnswers(string sampleId)
    {
        var document = JsonNode.Parse(File.ReadAllText(Path.Combine(RepositoryPaths.Samples, sampleId, "walkthrough.json")))!;
        var answers = new Dictionary<(int, string), JsonNode>();
        var steps = document["steps"]!.AsArray();
        for (var index = 0; index < steps.Count; index++)
        {
            foreach (var item in steps[index]!["items"]!.AsArray())
            {
                answers[(index, item!["target"]!.GetValue<string>())] = item["expected"]!.DeepClone();
            }
        }

        return answers;
    }

    public async Task<JsonElement> GetAsync(string path, CancellationToken cancellationToken) =>
        await client.GetFromJsonAsync<JsonElement>(new Uri($"/api/sessions/{SessionId}{path}", UriKind.Relative), cancellationToken);

    public Task<JsonElement> StepAsync(int step, CancellationToken cancellationToken) => GetAsync($"/steps/{Steps[step]}", cancellationToken);

    public async Task<JsonElement> DecideAsync(int step, string targetId, JsonNode answer, CancellationToken cancellationToken)
    {
        var body = new JsonObject { ["targetId"] = targetId, [AnswerMembers[step]] = answer.DeepClone() };
        using var response = await client.PostAsJsonAsync(new Uri($"/api/sessions/{SessionId}/steps/{Steps[step]}/decisions", UriKind.Relative), body, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
    }

    public async Task<HttpStatusCode> CompleteAsync(int step, CancellationToken cancellationToken)
    {
        using var response = await client.PostAsync(new Uri($"/api/sessions/{SessionId}/steps/{Steps[step]}/complete", UriKind.Relative), null, cancellationToken);
        return response.StatusCode;
    }

    /// <summary>Answers every pending item of a step from the walkthrough, with optional overrides, then completes the step.</summary>
    public async Task<Dictionary<string, JsonElement>> AnswerStepAsync(
        int step,
        Dictionary<(int Step, string Target), JsonNode> walkthrough,
        Dictionary<string, JsonNode>? overrides,
        CancellationToken cancellationToken)
    {
        var results = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var item in (await StepAsync(step, cancellationToken)).GetProperty("items").EnumerateArray())
        {
            var target = item.GetProperty("targetId").GetString()!;
            if (overrides?.TryGetValue(target, out var answer) != true && !walkthrough.TryGetValue((step, target), out answer))
            {
                answer = JsonNode.Parse(DefaultAnswer(step, item))!;
            }

            results[target] = await DecideAsync(step, target, answer!, cancellationToken);
        }

        (await CompleteAsync(step, cancellationToken)).ShouldBe(HttpStatusCode.OK);
        return results;
    }

    private static string DefaultAnswer(int step, JsonElement item) => step switch
    {
        0 => "\"concept\"",
        1 => $$"""{"label":"{{item.GetProperty("targetId").GetString()}}","description":null,"synonyms":[]}""",
        2 => """{"name":"relatesTo","direction":"forward","characteristics":[],"inferChain":false,"inverse":null}""",
        _ => $$"""{"label":"Rows","grain":"{{item.GetProperty("metric").GetProperty("tables")[0].GetProperty("name").GetString()}}","expression":"COUNT(*)","format":"number"}""",
    };
}
