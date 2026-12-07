using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Infrastructure.Sessions;

/// <summary>A bounded in-process queue of knowledge graph builds.</summary>
internal sealed class KnowledgeGraphQueue(IOptions<SessionStorageOptions> options) : IKnowledgeGraphScheduler
{
    private readonly Channel<SessionId> _channel = Channel.CreateBounded<SessionId>(
        new BoundedChannelOptions(options.Value.PipelineQueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
        });

    public ChannelReader<SessionId> Reader => _channel.Reader;

    public bool TrySchedule(SessionId sessionId) => _channel.Writer.TryWrite(sessionId);
}

/// <summary>Runs queued knowledge graph builds one at a time in the background.</summary>
internal sealed partial class KnowledgeGraphRunner(KnowledgeGraphQueue queue, IServiceScopeFactory scopeFactory, ILogger<KnowledgeGraphRunner> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var sessionId in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<KnowledgeGraphService>().BuildAsync(sessionId, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogRunFailed(exception, sessionId.Value);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Knowledge graph build crashed for session {SessionId}.")]
    private partial void LogRunFailed(Exception exception, string sessionId);
}
