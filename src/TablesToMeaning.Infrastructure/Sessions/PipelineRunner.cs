using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TablesToMeaning.Application.Pipeline;

namespace TablesToMeaning.Infrastructure.Sessions;

/// <summary>Runs queued pipelines one at a time in the background.</summary>
internal sealed partial class PipelineRunner(PipelineQueue queue, IServiceScopeFactory scopeFactory, ILogger<PipelineRunner> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var sessionId in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var pipeline = scope.ServiceProvider.GetRequiredService<OntologyPipeline>();
                await pipeline.RunAsync(sessionId, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogRunFailed(exception, sessionId.Value);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Pipeline run crashed for session {SessionId}.")]
    private partial void LogRunFailed(Exception exception, string sessionId);
}
