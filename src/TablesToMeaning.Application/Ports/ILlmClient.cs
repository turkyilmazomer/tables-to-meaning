namespace TablesToMeaning.Application.Ports;

/// <summary>Role of a message sent to a language model.</summary>
public enum LlmRole
{
    /// <summary>The application (us).</summary>
    User,

    /// <summary>A previous model answer (used in repair rounds).</summary>
    Assistant,
}

/// <summary>One message of a conversation with a language model.</summary>
/// <param name="Role">Who wrote it.</param>
/// <param name="Text">The text.</param>
public sealed record LlmMessage(LlmRole Role, string Text);

/// <summary>A request for a JSON answer that must match a schema.</summary>
/// <param name="System">System prompt.</param>
/// <param name="Messages">Conversation.</param>
/// <param name="JsonSchema">JSON Schema the answer must match.</param>
/// <param name="MaxOutputTokens">Upper bound for the answer.</param>
public sealed record LlmRequest(string System, IReadOnlyList<LlmMessage> Messages, string JsonSchema, int MaxOutputTokens);

/// <summary>A model answer.</summary>
/// <param name="Json">The answer text (expected to be JSON).</param>
/// <param name="ServedModel">The model that actually produced it (a server-side fallback may substitute one).</param>
/// <param name="InputTokens">Input tokens.</param>
/// <param name="OutputTokens">Output tokens.</param>
/// <param name="Refusal">The model declined (with a category, when known); <see cref="Json"/> is then empty.</param>
public sealed record LlmCompletion(string Json, string ServedModel, long InputTokens, long OutputTokens, string? Refusal = null);

/// <summary>Which provider and model a client talks to.</summary>
/// <param name="Provider">Provider name.</param>
/// <param name="Model">Requested model.</param>
/// <param name="InputPricePerMillion">USD per million input tokens (0 when unknown or free).</param>
/// <param name="OutputPricePerMillion">USD per million output tokens (0 when unknown or free).</param>
public sealed record LlmProviderInfo(string Provider, string Model, decimal InputPricePerMillion, decimal OutputPricePerMillion);

/// <summary>Calls a language model. Test hosts replace this with a fake; CI never reaches a real provider.</summary>
public interface ILlmClient
{
    /// <summary>Gets the provider and model this client uses.</summary>
    LlmProviderInfo Info { get; }

    /// <summary>Asks for a JSON answer that matches the request's schema.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The answer.</returns>
    Task<LlmCompletion> CompleteJsonAsync(LlmRequest request, CancellationToken cancellationToken);
}

/// <summary>Creates language model clients from configuration or a key the user brings.</summary>
public interface ILlmClientFactory
{
    /// <summary>Gets the configured provider, or <see langword="null"/> when AI suggestions are switched off.</summary>
    LlmProviderInfo? Configured { get; }

    /// <summary>
    /// Gets the models a run can use, default first: for Claude (configured, or with a key the user brings) the configured
    /// model and the other known Claude models; for other providers only the configured model.
    /// </summary>
    IReadOnlyList<LlmProviderInfo> Models { get; }

    /// <summary>Creates a client.</summary>
    /// <param name="userApiKey">A key the user supplied for this request only (never stored or logged); null to use the configured credentials.</param>
    /// <param name="model">One of <see cref="Models"/>; null for the default.</param>
    /// <returns>The client, or <see langword="null"/> when no provider is available.</returns>
    ILlmClient? Create(string? userApiKey, string? model);
}
