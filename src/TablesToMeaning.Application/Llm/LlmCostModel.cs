using TablesToMeaning.Application.Ports;

namespace TablesToMeaning.Application.Llm;

/// <summary>
/// Token and cost estimates for one generation run, calibrated on the bundled samples (M3 precompute, Claude Opus and
/// Sonnet): the API reported about 6,000 more input tokens per table than the prompt text suggests (structured-output
/// overhead and repair rounds), and 1,400–1,800 output tokens per table. The estimate errs slightly high.
/// </summary>
public static class LlmCostModel
{
    /// <summary>Rough characters per token for the prompt text.</summary>
    public const int CharactersPerToken = 4;

    /// <summary>Input tokens per table beyond the prompt text.</summary>
    public const int InputOverheadTokensPerTable = 6000;

    /// <summary>Output tokens per table.</summary>
    public const int OutputTokensPerTable = 1800;

    private const decimal TokensPerMillion = 1_000_000m;

    /// <summary>Estimated input tokens for one table: system prompt, table message and the per-table overhead.</summary>
    /// <param name="userMessage">The table's message.</param>
    /// <returns>Estimated input tokens.</returns>
    public static long InputTokensForTable(string userMessage) =>
        Tokens(PromptBuilder.System) + Tokens(userMessage) + InputOverheadTokensPerTable;

    /// <summary>Estimated cost in USD at the provider's prices (0 when free or unknown).</summary>
    /// <param name="provider">The provider and its prices.</param>
    /// <param name="inputTokens">Input tokens.</param>
    /// <param name="outputTokens">Output tokens.</param>
    /// <returns>The cost.</returns>
    public static decimal Cost(LlmProviderInfo? provider, long inputTokens, long outputTokens) => provider is null
        ? 0
        : ((inputTokens * provider.InputPricePerMillion) + (outputTokens * provider.OutputPricePerMillion)) / TokensPerMillion;

    private static long Tokens(string text) => (text.Length + CharactersPerToken - 1) / CharactersPerToken;
}
