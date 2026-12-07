using TablesToMeaning.Application.Llm;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.UseCases;
using TablesToMeaning.Domain.Suggestions;

namespace TablesToMeaning.Api.Contracts;

/// <summary>Provider and model.</summary>
/// <param name="Provider">Provider name.</param>
/// <param name="Model">Requested model.</param>
public sealed record LlmProviderDto(string Provider, string Model)
{
    /// <summary>Maps provider information.</summary>
    /// <param name="info">The information.</param>
    /// <returns>The DTO, or null.</returns>
    public static LlmProviderDto? From(LlmProviderInfo? info) => info is null ? null : new(info.Provider, info.Model);
}

/// <summary>How a suggestion set was produced.</summary>
/// <param name="Provider">Provider.</param>
/// <param name="RequestedModel">Requested model.</param>
/// <param name="ServedModels">Models that actually answered.</param>
/// <param name="PromptVersion">Prompt version.</param>
/// <param name="DataPolicy">What was sent.</param>
/// <param name="GeneratedAt">When.</param>
/// <param name="InputTokens">Input tokens.</param>
/// <param name="OutputTokens">Output tokens.</param>
public sealed record LlmRunDto(
    string Provider,
    string RequestedModel,
    IReadOnlyList<string> ServedModels,
    string PromptVersion,
    LlmDataPolicy DataPolicy,
    DateTimeOffset GeneratedAt,
    long InputTokens,
    long OutputTokens)
{
    /// <summary>Maps run information.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The DTO, or null.</returns>
    public static LlmRunDto? From(LlmRunInfo? run) => run is null
        ? null
        : new(run.Provider, run.RequestedModel, run.ServedModels, run.PromptVersion, run.DataPolicy, run.GeneratedAt, run.InputTokens, run.OutputTokens);
}

/// <summary>AI suggestion status of a session.</summary>
/// <param name="Configured">Provider configured on the server (null when switched off).</param>
/// <param name="Run">How the current suggestions were produced.</param>
/// <param name="AiTables">Tables with AI suggestions.</param>
/// <param name="AiReferences">Accepted AI-proposed references.</param>
/// <param name="CanGenerate">Generation is still possible.</param>
/// <param name="Models">Models a run can use; the default is marked.</param>
public sealed record LlmStatusDto(LlmProviderDto? Configured, LlmRunDto? Run, int AiTables, int AiReferences, bool CanGenerate, IReadOnlyList<LlmModelDto> Models)
{
    /// <summary>Maps a status.</summary>
    /// <param name="status">The status.</param>
    /// <returns>The DTO.</returns>
    public static LlmStatusDto From(LlmStatus status) =>
        new(
            LlmProviderDto.From(status.Configured),
            LlmRunDto.From(status.Run),
            status.AiTables,
            status.AiReferences,
            status.CanGenerate,
            [.. status.Models.Select((model, index) => new LlmModelDto(model.Model, model.InputPricePerMillion, model.OutputPricePerMillion, index == 0))]);
}

/// <summary>What would be sent to the model.</summary>
/// <param name="Provider">Provider and model.</param>
/// <param name="DataPolicy">What is sent.</param>
/// <param name="System">System prompt.</param>
/// <param name="Tables">One message per table.</param>
/// <param name="EstimatedInputTokens">Approximate input tokens.</param>
/// <param name="EstimatedOutputTokens">Approximate output tokens.</param>
/// <param name="EstimatedCostUsd">Approximate cost.</param>
public sealed record LlmPreviewDto(
    LlmProviderDto? Provider,
    LlmDataPolicy DataPolicy,
    string System,
    IReadOnlyList<LlmPreviewTableDto> Tables,
    long EstimatedInputTokens,
    long EstimatedOutputTokens,
    decimal EstimatedCostUsd)
{
    /// <summary>Maps a preview.</summary>
    /// <param name="preview">The preview.</param>
    /// <returns>The DTO.</returns>
    public static LlmPreviewDto From(LlmPreview preview) => new(
        LlmProviderDto.From(preview.Provider),
        preview.DataPolicy,
        preview.System,
        [.. preview.Tables.Select(table => new LlmPreviewTableDto(table.Table, table.User, table.EstimatedInputTokens))],
        preview.EstimatedInputTokens,
        preview.EstimatedOutputTokens,
        preview.EstimatedCostUsd);
}

/// <summary>The message for one table.</summary>
/// <param name="Table">Table.</param>
/// <param name="User">Exact message.</param>
/// <param name="EstimatedInputTokens">Approximate tokens.</param>
public sealed record LlmPreviewTableDto(string Table, string User, long EstimatedInputTokens);

/// <summary>Request to generate AI suggestions.</summary>
/// <param name="DataPolicy">What is sent (default: everything).</param>
/// <param name="Model">One of the offered models (default: the configured default).</param>
public sealed record GenerateSuggestionsRequest(LlmDataPolicy? DataPolicy, string? Model = null);

/// <summary>A model a run can use.</summary>
/// <param name="Model">Model id.</param>
/// <param name="InputPricePerMillion">USD per million input tokens (0 when free or unknown).</param>
/// <param name="OutputPricePerMillion">USD per million output tokens (0 when free or unknown).</param>
/// <param name="IsDefault">Used when no model is chosen.</param>
public sealed record LlmModelDto(string Model, decimal InputPricePerMillion, decimal OutputPricePerMillion, bool IsDefault);

/// <summary>A progress event of a generation run (Server-Sent Events).</summary>
/// <param name="Type"><c>llm.table</c>, <c>llm.completed</c> or <c>llm.failed</c>.</param>
/// <param name="Table">Table just finished.</param>
/// <param name="Done">Tables finished.</param>
/// <param name="Total">All tables.</param>
/// <param name="ServedModel">Model that answered.</param>
/// <param name="Errors">Problems left after repair.</param>
/// <param name="Message">User-safe message.</param>
/// <param name="Run">Run information on completion.</param>
public sealed record LlmEventDto(string Type, string? Table, int Done, int Total, string? ServedModel, int Errors, string? Message, LlmRunDto? Run)
{
    /// <summary>Maps a progress update.</summary>
    /// <param name="progress">The progress.</param>
    /// <returns>The DTO.</returns>
    public static LlmEventDto From(LlmProgress progress) =>
        new("llm.table", progress.Table, progress.Done, progress.Total, progress.ServedModel, progress.Errors, null, null);
}
