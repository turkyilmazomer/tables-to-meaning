using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TablesToMeaning.Application.Ports;

namespace TablesToMeaning.Infrastructure.Sessions;

/// <summary>
/// Fills the knowledge graph cache at start-up with the decision set most Explore sessions reach: Auto mode, which in
/// Explore applies the walkthrough's answers (the same decisions as a user who follows the walkthrough). It runs the real
/// pipeline on a hidden session per sample (so the keys match real sessions), hands the session's world to the agents'
/// sample worlds, and deletes it.
/// Off when <c>KnowledgeGraph:WarmCache</c> is false; <c>KnowledgeGraph:WarmSamples</c> (comma-separated) limits it to some samples.
/// </summary>
internal sealed partial class KnowledgeGraphWarmup(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<KnowledgeGraphWarmup> logger) : BackgroundService
{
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
        var (sessionId, ready) = await HiddenSampleSession.CreateAsync(services, sampleId, cancellationToken);
        if (sessionId is not { } id)
        {
            return;
        }

        try
        {
            if (ready)
            {
                // The same session gives agents their sample world, so the first open_sample does not wait.
                await services.GetRequiredService<SampleAgentWorlds>().CaptureAsync(services, sampleId, id, cancellationToken);
                LogWarmed(sampleId);
            }
        }
        finally
        {
            await services.GetRequiredService<ISessionStore>().DeleteAsync(id, CancellationToken.None);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Knowledge graph cache warmed for {SampleId}.")]
    private partial void LogWarmed(string sampleId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Knowledge graph cache warm-up failed for {SampleId}.")]
    private partial void LogWarmupFailed(Exception exception, string sampleId);
}
