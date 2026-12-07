using System.Globalization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Usage;

namespace TablesToMeaning.Infrastructure.Usage;

/// <summary>
/// Loads the usage counts at start-up, writes them every few minutes when they changed and once more at shutdown, and
/// logs today's counts every hour (counts only: no address, id or question).
/// </summary>
internal sealed partial class UsageFlusher(UsageCounter counter, IUsageStore store, TimeProvider time, ILogger<UsageFlusher> logger) : BackgroundService
{
    private static readonly TimeSpan SaveInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SummaryInterval = TimeSpan.FromHours(1);

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await SaveAsync(CancellationToken.None);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            counter.Load(await store.LoadAsync(stoppingToken));
        }
        catch (Exception exception) when (exception is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            LogLoadFailed(exception);
        }

        var lastSummary = time.GetUtcNow();
        using var timer = new PeriodicTimer(SaveInterval, time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await SaveAsync(stoppingToken);
            if (time.GetUtcNow() - lastSummary >= SummaryInterval)
            {
                lastSummary = time.GetUtcNow();
                LogSummary();
            }
        }
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        if (!counter.Dirty)
        {
            return;
        }

        try
        {
            await store.SaveAsync(counter.Snapshot(), cancellationToken);
            counter.MarkSaved();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogSaveFailed(exception);
        }
    }

    private void LogSummary()
    {
        if (!logger.IsEnabled(LogLevel.Information) || counter.Snapshot() is not [.., var today])
        {
            return;
        }

        var counts = string.Join(", ", today.Counts.Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}={pair.Value}")));
        LogUsage(today.Date, counts);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Usage {Date}: {Counts}")]
    private partial void LogUsage(string date, string counts);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The usage counts could not be read; counting starts from zero.")]
    private partial void LogLoadFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The usage counts could not be written.")]
    private partial void LogSaveFailed(Exception exception);
}
