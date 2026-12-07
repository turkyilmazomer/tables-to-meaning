using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Application.UseCases;

namespace TablesToMeaning.Infrastructure.Sessions;

/// <summary>
/// Fills the knowledge graph cache at start-up with the decision set most Explore sessions reach: Auto mode, which in
/// Explore applies the walkthrough's answers (the same decisions as a user who follows the walkthrough). It runs the real
/// pipeline on a hidden session per sample (so the keys match real sessions) and deletes it.
/// Off when <c>KnowledgeGraph:WarmCache</c> is false; <c>KnowledgeGraph:WarmSamples</c> (comma-separated) limits it to some samples.
/// </summary>
internal sealed partial class KnowledgeGraphWarmup(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<KnowledgeGraphWarmup> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(3);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.Equals(configuration["KnowledgeGraph:WarmCache"], bool.FalseString, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var only = configuration["KnowledgeGraph:WarmSamples"]?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var sampleId in services.GetRequiredService<ISampleCatalog>().List().Select(sample => sample.Id).Where(id => only is null || only.Contains(id, StringComparer.Ordinal)))
        {
            try
            {
                await WarmAsync(services, sampleId, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogWarmupFailed(exception, sampleId);
            }
        }
    }

    private async Task WarmAsync(IServiceProvider services, string sampleId, CancellationToken cancellationToken)
    {
        var store = services.GetRequiredService<ISessionStore>();
        var created = await services.GetRequiredService<CreateSessionFromSample>().ExecuteAsync(sampleId, cancellationToken);
        if (created.SessionId is not { } sessionId)
        {
            return;
        }

        try
        {
            if (!await WaitAsync(() => PipelineDoneAsync(store, sessionId, cancellationToken), cancellationToken))
            {
                return;
            }

            await services.GetRequiredService<GuidedSessionService>().AutoAsync(sessionId, cancellationToken);
            await WaitAsync(() => KnowledgeGraphDoneAsync(store, sessionId, cancellationToken), cancellationToken);
            LogWarmed(sampleId);
        }
        finally
        {
            await store.DeleteAsync(sessionId, CancellationToken.None);
        }
    }

    private static async Task<bool> PipelineDoneAsync(ISessionStore store, SessionId sessionId, CancellationToken cancellationToken) =>
        (await store.FindAsync(sessionId, cancellationToken))?.Status is SessionStatus.Completed or SessionStatus.Failed;

    private static async Task<bool> KnowledgeGraphDoneAsync(ISessionStore store, SessionId sessionId, CancellationToken cancellationToken) =>
        (await store.ReadArtifactAsync<KnowledgeGraphState>(sessionId, SessionArtifact.KnowledgeGraph, cancellationToken))?.Status is KnowledgeGraphStatus.Completed or KnowledgeGraphStatus.Failed;

    private static async Task<bool> WaitAsync(Func<Task<bool>> done, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow + MaxWait;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await done())
            {
                return true;
            }

            await Task.Delay(PollInterval, cancellationToken);
        }

        return false;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Knowledge graph cache warmed for {SampleId}.")]
    private partial void LogWarmed(string sampleId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Knowledge graph cache warm-up failed for {SampleId}.")]
    private partial void LogWarmupFailed(Exception exception, string sampleId);
}
