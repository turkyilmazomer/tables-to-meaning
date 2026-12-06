using System.Collections.Concurrent;
using System.Text.Json;
using OntologyPlayground.Application.Ports;
using OntologyPlayground.Application.Querying;

namespace OntologyPlayground.Tests.Shared;

/// <summary>One call to <see cref="ScriptedLlm"/>.</summary>
/// <param name="IsLinking">The call links phrases (otherwise it asks for SQL).</param>
/// <param name="SchemaOnly">The SQL call has the CREATE TABLE statements only.</param>
/// <param name="Round">0 for the first answer, then one per repair round.</param>
/// <param name="Prompt">The first user message.</param>
/// <param name="Last">The last user message (a repair message in later rounds).</param>
internal sealed record ScriptedCall(bool IsLinking, bool SchemaOnly, int Round, string Prompt, string Last);

/// <summary>A model stand-in for question answering: no network; answers come from a script.</summary>
internal sealed class ScriptedLlm(Func<ScriptedCall, string?> script) : ILlmClient
{
    public const string Model = "scripted-model";

    private readonly ConcurrentQueue<LlmRequest> _requests = new();

    public LlmProviderInfo Info { get; } = new("fake", Model, 1m, 2m);

    public IReadOnlyList<LlmRequest> Requests => [.. _requests];

    public Task<LlmCompletion> CompleteJsonAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _requests.Enqueue(request);
        var call = new ScriptedCall(
            request.System == QueryPromptBuilder.LinkSystem,
            request.System == QueryPromptBuilder.SchemaOnlySqlSystem,
            request.Messages.Count / 2,
            request.Messages[0].Text,
            request.Messages[^1].Text);
        var json = script(call);
        return Task.FromResult(json is null
            ? new LlmCompletion(string.Empty, Model, 10, 0, "cyber")
            : new LlmCompletion(json, Model, call.Prompt.Length / 4, json.Length / 4));
    }

    /// <summary>A linking answer.</summary>
    public static string Links(params (string Text, string ElementId)[] links) => Links(links, []);

    /// <summary>A linking answer with unlinked phrases.</summary>
    public static string Links((string Text, string ElementId)[] links, (string Text, bool Essential)[] unlinked) => JsonSerializer.Serialize(new
    {
        links = links.Select(link => new { text = link.Text, elementId = link.ElementId }),
        unlinked = unlinked.Select(term => new { text = term.Text, essential = term.Essential }),
    });

    /// <summary>A SQL answer.</summary>
    public static string Sql(string sql) => JsonSerializer.Serialize(new { sql, explanation = "Scripted." });
}

/// <summary>A factory that hands out one scripted client, for the configured provider and for user keys.</summary>
internal sealed class ScriptedLlmFactory(ILlmClient client, bool configured) : ILlmClientFactory
{
    private readonly ConcurrentQueue<string?> _keys = new();

    public LlmProviderInfo? Configured => configured ? client.Info : null;

    public IReadOnlyList<LlmProviderInfo> Models => [client.Info];

    public IReadOnlyList<string?> Keys => [.. _keys];

    public ILlmClient? Create(string? userApiKey, string? model)
    {
        _keys.Enqueue(userApiKey);
        return configured || !string.IsNullOrWhiteSpace(userApiKey) ? client : null;
    }
}
