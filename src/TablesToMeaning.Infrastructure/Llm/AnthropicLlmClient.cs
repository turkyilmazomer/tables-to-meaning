using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Beta;
using Anthropic.Models.Beta.Messages;
using TablesToMeaning.Application.Ports;

namespace TablesToMeaning.Infrastructure.Llm;

/// <summary>
/// Claude through the official Anthropic SDK: structured output (JSON schema), explicit effort, and server-side
/// fallback (<c>fallbacks: "default"</c>) for refusals. The model that actually answered is reported from the response.
/// </summary>
internal sealed class AnthropicLlmClient : ILlmClient
{
    private const string RefusalStopReason = "refusal";
    private readonly AnthropicClient _client;
    private readonly string _effort;

    /// <param name="info">Provider, model and prices.</param>
    /// <param name="effort">Effort level (low, medium, high, xhigh, max).</param>
    /// <param name="apiKey">A key for this client only; null to use the signed-in profile or <c>ANTHROPIC_API_KEY</c>.</param>
    /// <param name="httpClient">Transport override for offline tests; null in production.</param>
    public AnthropicLlmClient(LlmProviderInfo info, string effort, string? apiKey, HttpClient? httpClient = null)
    {
        Info = info;
        _effort = effort;
        _client = (apiKey, httpClient) switch
        {
            (null, null) => new AnthropicClient(),
            (null, { } transport) => new AnthropicClient { HttpClient = transport, MaxRetries = 0 },
            ({ } key, null) => new AnthropicClient { ApiKey = key },
            ({ } key, { } transport) => new AnthropicClient { ApiKey = key, HttpClient = transport, MaxRetries = 0 },
        };
    }

    public LlmProviderInfo Info { get; }

    public async Task<LlmCompletion> CompleteJsonAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        var parameters = new MessageCreateParams
        {
            Model = Info.Model,
            MaxTokens = request.MaxOutputTokens,
            System = request.System,
            Messages = [.. request.Messages.Select(ToParam)],
            OutputConfig = new BetaOutputConfig
            {
                Effort = ParseEffort(_effort),
                Format = new BetaJsonOutputFormat { Schema = SchemaDictionary(request.JsonSchema) },
            },
            Betas = [AnthropicBeta.ServerSideFallback2026_07_01],
            Fallbacks = new Default(),
        };

        var response = await _client.Beta.Messages.Create(parameters, cancellationToken);
        var servedModel = response.Model.Raw();
        if (string.Equals(response.StopReason?.Raw(), RefusalStopReason, StringComparison.Ordinal))
        {
            return new LlmCompletion(string.Empty, servedModel, response.Usage.InputTokens, response.Usage.OutputTokens, response.StopDetails?.Category?.Raw() ?? "unspecified");
        }

        var text = new StringBuilder();
        foreach (var block in response.Content.Select(block => block.Value).OfType<BetaTextBlock>())
        {
            text.Append(block.Text);
        }

        return new LlmCompletion(text.ToString(), servedModel, response.Usage.InputTokens, response.Usage.OutputTokens);
    }

    private static BetaMessageParam ToParam(LlmMessage message) => message.Role == LlmRole.User
        ? new BetaUserMessageParam { Content = message.Text }
        : new BetaAssistantMessageParam { Content = message.Text };

    private static Effort ParseEffort(string effort) => effort.ToLowerInvariant() switch
    {
        "low" => Effort.Low,
        "high" => Effort.High,
        "xhigh" => Effort.Xhigh,
        "max" => Effort.Max,
        _ => Effort.Medium,
    };

    private static Dictionary<string, JsonElement> SchemaDictionary(string schema)
    {
        using var document = JsonDocument.Parse(schema);
        return document.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.Clone(), StringComparer.Ordinal);
    }
}
