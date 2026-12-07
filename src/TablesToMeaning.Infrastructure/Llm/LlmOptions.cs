namespace TablesToMeaning.Infrastructure.Llm;

/// <summary>Supported AI providers.</summary>
public enum LlmProvider
{
    /// <summary>AI suggestions are switched off (default; samples still use precomputed suggestions).</summary>
    None,

    /// <summary>Claude through the official Anthropic SDK.</summary>
    Anthropic,

    /// <summary>Any OpenAI-compatible chat completions endpoint.</summary>
    OpenAICompatible,

    /// <summary>A local Ollama server (free, no key).</summary>
    Ollama,
}

/// <summary>AI provider settings (section <c>Llm</c>). API keys come from the environment, never from this file.</summary>
public sealed class LlmOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Llm";

    /// <summary>Gets or sets the provider.</summary>
    public LlmProvider Provider { get; set; } = LlmProvider.None;

    /// <summary>Gets or sets the default model (see <c>docs/evaluation.md</c> for why Sonnet is the default).</summary>
    public string Model { get; set; } = ClaudeModels.Sonnet;

    /// <summary>Gets or sets the effort level for Claude (<c>low</c>, <c>medium</c>, <c>high</c>, <c>xhigh</c>, <c>max</c>).</summary>
    public string Effort { get; set; } = "medium";

    /// <summary>Gets or sets the endpoint for OpenAI-compatible providers and Ollama (for example <c>http://localhost:11434</c>).</summary>
    public string? Endpoint { get; set; }

    /// <summary>Gets or sets the environment variable that holds the key for OpenAI-compatible providers.</summary>
    public string ApiKeyEnvironmentVariable { get; set; } = "OPENAI_API_KEY";

    /// <summary>Gets or sets the USD price per million input tokens of the default model; null uses the known Claude price (0 when unknown).</summary>
    public decimal? InputPricePerMillion { get; set; }

    /// <summary>Gets or sets the USD price per million output tokens of the default model; null uses the known Claude price (0 when unknown).</summary>
    public decimal? OutputPricePerMillion { get; set; }
}
