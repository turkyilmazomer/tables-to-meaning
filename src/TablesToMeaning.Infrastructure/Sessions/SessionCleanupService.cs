using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TablesToMeaning.Application.Ports;

namespace TablesToMeaning.Infrastructure.Sessions;

/// <summary>Deletes sessions older than the time-to-live (24 hours by default), at startup and then periodically; sessions an account keeps stay.</summary>
internal sealed partial class SessionCleanupService(
    ISessionStore store,
    IAccountStore accounts,
    ISessionEventFeed events,
    IOptions<SessionStorageOptions> options,
    TimeProvider timeProvider,
    ILogger<SessionCleanupService> logger) : BackgroundService
{
    /// <summary>Deletes expired sessions once.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of deleted sessions.</returns>
    public async Task<int> CleanupOnceAsync(CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow() - options.Value.TimeToLive;
        var deleted = await store.DeleteCreatedBeforeAsync(cutoff, await accounts.AllSavedAsync(cancellationToken), cancellationToken);
        foreach (var sessionId in deleted)
        {
            events.Remove(sessionId);
        }

        if (deleted.Count > 0)
        {
            LogDeleted(deleted.Count);
        }

        return deleted.Count;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.CleanupInterval, timeProvider);
        do
        {
            try
            {
                await CleanupOnceAsync(stoppingToken);
            }
            catch (IOException exception)
            {
                LogCleanupFailed(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} expired sessions.")]
    private partial void LogDeleted(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Session cleanup failed; will retry on the next tick.")]
    private partial void LogCleanupFailed(Exception exception);
}
