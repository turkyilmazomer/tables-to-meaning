using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.Llm;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Suggestions;

namespace TablesToMeaning.Application.UseCases;

/// <summary>AI suggestion status of a session.</summary>
/// <param name="Configured">The provider configured on the server, or null when switched off.</param>
/// <param name="Run">How the current suggestions were produced (null when there are none).</param>
/// <param name="AiTables">Tables with AI suggestions.</param>
/// <param name="AiReferences">AI-proposed references accepted after the coverage check.</param>
/// <param name="CanGenerate">Generation is possible (step 1 not completed yet).</param>
/// <param name="Models">Models a run can use, default first.</param>
public sealed record LlmStatus(LlmProviderInfo? Configured, LlmRunInfo? Run, int AiTables, int AiReferences, bool CanGenerate, IReadOnlyList<LlmProviderInfo> Models);

/// <summary>What would be sent to the model.</summary>
/// <param name="Provider">Provider and model (null when only a user key could be used).</param>
/// <param name="DataPolicy">What is sent.</param>
/// <param name="System">The system prompt.</param>
/// <param name="Tables">One user message per table, in order.</param>
/// <param name="EstimatedInputTokens">Approximate input tokens (about four characters per token).</param>
/// <param name="EstimatedOutputTokens">Approximate output tokens.</param>
/// <param name="EstimatedCostUsd">Approximate cost (0 when the price is unknown).</param>
public sealed record LlmPreview(
    LlmProviderInfo? Provider,
    LlmDataPolicy DataPolicy,
    string System,
    IReadOnlyList<LlmPreviewTable> Tables,
    long EstimatedInputTokens,
    long EstimatedOutputTokens,
    decimal EstimatedCostUsd);

/// <summary>The message for one table.</summary>
/// <param name="Table">Table name.</param>
/// <param name="User">Exact user message.</param>
/// <param name="EstimatedInputTokens">Approximate input tokens including the system prompt.</param>
public sealed record LlmPreviewTable(string Table, string User, long EstimatedInputTokens);

/// <summary>Model choice shared by preview and generation.</summary>
internal static class LlmModelChoice
{
    public const string UnknownModelMessage = "Unknown model; choose one of the offered models.";

    /// <summary>Whether a requested model is offered (null means the default).</summary>
    public static bool IsOffered(ILlmClientFactory factory, string? model) =>
        model is null || factory.Models.Any(candidate => candidate.Model == model);

    /// <summary>The provider and prices for an estimate: the requested model, or the configured default.</summary>
    public static LlmProviderInfo? For(ILlmClientFactory factory, string? model) =>
        model is null ? factory.Configured : factory.Models.First(candidate => candidate.Model == model);
}

/// <summary>Reports whether AI suggestions exist, who produced them, and whether they can be generated.</summary>
public sealed class GetLlmStatus(ISessionStore store, ILlmClientFactory factory)
{
    /// <summary>Reads the status.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The status, or a failure.</returns>
    public async Task<GuidedResult<LlmStatus>> ExecuteAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        var workspace = await store.FindAsync(sessionId, cancellationToken);
        if (workspace is null)
        {
            return GuidedResult.Failure<LlmStatus>(GuidedOutcome.SessionNotFound);
        }

        var set = await store.ReadArtifactAsync<LlmSuggestionSet>(sessionId, SessionArtifact.Suggestions, cancellationToken);
        var schema = await store.ReadArtifactAsync<SessionSchema>(sessionId, SessionArtifact.Schema, cancellationToken);
        var state = await store.ReadArtifactAsync<GuidedSessionState>(sessionId, SessionArtifact.Guided, cancellationToken);
        var references = schema?.Schema.ForeignKeys.Count(foreignKey => foreignKey.Provenance.Evidence.Any(evidence => evidence.Kind == LlmSchemaUpdater.ProposalEvidence)) ?? 0;
        var canGenerate = workspace.Status == SessionStatus.Completed && state?.IsCompleted(GuidedStepKind.ClassifyTables) != true;
        return GuidedResult.Success(new LlmStatus(factory.Configured, set?.Run, set?.Tables.Count ?? 0, references, canGenerate, factory.Models));
    }
}

/// <summary>Shows exactly what would be sent to the model, with a rough token and cost estimate.</summary>
public sealed class PreviewLlmPayload(ISessionStore store, ILlmClientFactory factory)
{
    private const int CostDecimals = 2;

    /// <summary>Builds the preview.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="policy">What would be sent.</param>
    /// <param name="model">The model the estimate is for; null for the configured default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The preview, or a failure.</returns>
    public async Task<GuidedResult<LlmPreview>> ExecuteAsync(SessionId sessionId, LlmDataPolicy policy, string? model, CancellationToken cancellationToken)
    {
        if (!LlmModelChoice.IsOffered(factory, model))
        {
            return GuidedResult.Failure<LlmPreview>(GuidedOutcome.InvalidAnswer, LlmModelChoice.UnknownModelMessage);
        }

        var schema = await store.ReadArtifactAsync<SessionSchema>(sessionId, SessionArtifact.Schema, cancellationToken);
        if (await store.FindAsync(sessionId, cancellationToken) is null)
        {
            return GuidedResult.Failure<LlmPreview>(GuidedOutcome.SessionNotFound);
        }

        if (schema is null)
        {
            return GuidedResult.Failure<LlmPreview>(GuidedOutcome.NotReady);
        }

        var tables = LlmSuggestionService.Preview(LlmSchemaUpdater.WithoutProposals(schema), policy)
            .Select(table => new LlmPreviewTable(table.Table, table.User, LlmCostModel.InputTokensForTable(table.User)))
            .ToList();
        var input = tables.Sum(table => table.EstimatedInputTokens);
        var output = (long)tables.Count * LlmCostModel.OutputTokensPerTable;
        var provider = LlmModelChoice.For(factory, model);
        var cost = LlmCostModel.Cost(provider, input, output);
        return GuidedResult.Success(new LlmPreview(provider, policy, PromptBuilder.System, tables, input, output, decimal.Round(cost, CostDecimals)));
    }
}

/// <summary>
/// Generates AI suggestions for a session (before step 1 is completed, because proposed references can change the
/// schema), confirms proposed references by value coverage, and rebuilds the ontology.
/// </summary>
public sealed class GenerateLlmSuggestions(
    ISessionStore store,
    ILlmClientFactory factory,
    LlmSuggestionService service,
    PipelineAdapters adapters,
    GuidedSessionService guided)
{
    /// <summary>Runs the generation.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="policy">What is sent.</param>
    /// <param name="userApiKey">A key the user supplied for this request only (never stored or logged).</param>
    /// <param name="model">One of the offered models; null for the default.</param>
    /// <param name="progress">Called after each table.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The run information, or a failure.</returns>
    public async Task<GuidedResult<LlmRunInfo>> ExecuteAsync(
        SessionId sessionId,
        LlmDataPolicy policy,
        string? userApiKey,
        string? model,
        Func<LlmProgress, Task>? progress,
        CancellationToken cancellationToken)
    {
        if (!LlmModelChoice.IsOffered(factory, model))
        {
            return GuidedResult.Failure<LlmRunInfo>(GuidedOutcome.InvalidAnswer, LlmModelChoice.UnknownModelMessage);
        }

        var workspace = await store.FindAsync(sessionId, cancellationToken);
        if (workspace is null)
        {
            return GuidedResult.Failure<LlmRunInfo>(GuidedOutcome.SessionNotFound);
        }

        var schema = await store.ReadArtifactAsync<SessionSchema>(sessionId, SessionArtifact.Schema, cancellationToken);
        if (workspace.Status != SessionStatus.Completed || schema is null)
        {
            return GuidedResult.Failure<LlmRunInfo>(GuidedOutcome.NotReady);
        }

        var state = await store.ReadArtifactAsync<GuidedSessionState>(sessionId, SessionArtifact.Guided, cancellationToken);
        if (state?.IsCompleted(GuidedStepKind.ClassifyTables) == true)
        {
            return GuidedResult.Failure<LlmRunInfo>(GuidedOutcome.StepReadOnly, "AI suggestions can only be generated before step 1 is completed.");
        }

        var client = factory.Create(userApiKey, model);
        if (client is null)
        {
            return GuidedResult.Failure<LlmRunInfo>(GuidedOutcome.ProviderUnavailable, "No AI provider is configured. Add your own API key or configure a provider.");
        }

        var database = await adapters.Ingestor.IngestAsync(workspace.DatabasePath, cancellationToken);
        var set = await service.GenerateAsync(LlmSchemaUpdater.WithoutProposals(schema), policy, client, null, progress, cancellationToken);
        var (updated, _) = await LlmSchemaUpdater.ApplyAsync(schema, set, database, adapters.ForeignKeyInferrer, cancellationToken);
        await store.WriteArtifactAsync(sessionId, SessionArtifact.Schema, updated, cancellationToken);
        await store.WriteArtifactAsync(sessionId, SessionArtifact.Suggestions, set, cancellationToken);
        await guided.RebuildAsync(sessionId, cancellationToken);
        return GuidedResult.Success(set.Run);
    }
}

/// <summary>Auto mode: completes steps 1–4 with the walkthrough's answers in Explore, otherwise with the suggestions the policy applies.</summary>
public sealed class RunAutoMode(GuidedSessionService guided)
{
    /// <summary>Runs Auto mode.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The overview, or a failure.</returns>
    public Task<GuidedResult<SessionOverview>> ExecuteAsync(SessionId sessionId, CancellationToken cancellationToken) =>
        guided.AutoAsync(sessionId, cancellationToken);
}
