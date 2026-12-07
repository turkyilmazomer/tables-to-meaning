using System.ClientModel;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using TablesToMeaning.Application.Ports;
using OpenAI;

namespace TablesToMeaning.Infrastructure.Llm;

/// <summary>
/// Creates the configured client. A key the user brings is used for that request only and selects Claude when no
/// provider is configured. Real clients are never created in CI (<see cref="RealLlmGuard"/>).
/// </summary>
internal sealed class LlmClientFactory(IOptions<LlmOptions> options) : ILlmClientFactory
{
    /// <summary>Reads environment variables (replaced in tests so the CI guard can be exercised either way).</summary>
    internal Func<string, string?> ReadEnvironment { get; init; } = Environment.GetEnvironmentVariable;

    public LlmProviderInfo? Configured => options.Value.Provider == LlmProvider.None ? null : Describe(options.Value, options.Value.Provider, options.Value.Model);

    private readonly Lazy<IReadOnlyList<LlmProviderInfo>> _models = new(() => ModelsFor(options.Value));

    public IReadOnlyList<LlmProviderInfo> Models => _models.Value;

    public ILlmClient? Create(string? userApiKey, string? model)
    {
        var settings = options.Value;
        var provider = settings.Provider == LlmProvider.None && !string.IsNullOrWhiteSpace(userApiKey) ? LlmProvider.Anthropic : settings.Provider;
        if (provider == LlmProvider.None)
        {
            return null;
        }

        var info = Resolve(provider, model);
        RealLlmGuard.EnsureAllowed(ReadEnvironment);
        var key = string.IsNullOrWhiteSpace(userApiKey) ? null : userApiKey.Trim();
        return provider switch
        {
            LlmProvider.Anthropic => new AnthropicLlmClient(info, settings.Effort, key),
            LlmProvider.Ollama => new ChatClientLlmClient(info, OllamaChatClients.Create(settings.Endpoint, settings.Model)),
            _ => new ChatClientLlmClient(info, OpenAiCompatible(settings, key ?? ReadEnvironment(settings.ApiKeyEnvironmentVariable))),
        };
    }

    private static IReadOnlyList<LlmProviderInfo> ModelsFor(LlmOptions settings) =>
        settings.Provider is LlmProvider.Ollama or LlmProvider.OpenAICompatible
            ? [Describe(settings, settings.Provider, settings.Model)]
            : [.. ClaudeModels.Known.Select(known => known.Model).Prepend(settings.Model).Distinct(StringComparer.Ordinal).Select(model => Describe(settings, LlmProvider.Anthropic, model))];

    private static IChatClient OpenAiCompatible(LlmOptions settings, string? apiKey)
    {
        var key = apiKey
            ?? throw new InvalidOperationException($"Set {settings.ApiKeyEnvironmentVariable} for the OpenAI-compatible provider.");
        var clientOptions = new OpenAIClientOptions();
        if (!string.IsNullOrWhiteSpace(settings.Endpoint))
        {
            clientOptions.Endpoint = new Uri(settings.Endpoint);
        }

        return new OpenAIClient(new ApiKeyCredential(key), clientOptions).GetChatClient(settings.Model).AsIChatClient();
    }

    /// <summary>Provider, model and prices: configured prices apply to the default model, otherwise the known Claude price, otherwise 0.</summary>
    private static LlmProviderInfo Describe(LlmOptions settings, LlmProvider provider, string model)
    {
        if (provider == LlmProvider.Ollama)
        {
            return new LlmProviderInfo(provider.ToString(), model, 0, 0);
        }

        var isDefault = model == settings.Model;
        var known = ClaudeModels.Price(model);
        return new LlmProviderInfo(
            provider.ToString(),
            model,
            (isDefault ? settings.InputPricePerMillion : null) ?? known?.Input ?? 0,
            (isDefault ? settings.OutputPricePerMillion : null) ?? known?.Output ?? 0);
    }

    private LlmProviderInfo Resolve(LlmProvider provider, string? model) => model is null
        ? Describe(options.Value, provider, options.Value.Model)
        : Models.FirstOrDefault(candidate => candidate.Model == model) ?? throw new ArgumentException($"Unknown model {model}.", nameof(model));
}
