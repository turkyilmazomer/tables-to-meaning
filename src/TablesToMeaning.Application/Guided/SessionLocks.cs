using System.Collections.Concurrent;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Guided;

/// <summary>Serializes read-modify-write operations on a session's guided state (single process).</summary>
public sealed class SessionLocks
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal);

    /// <summary>Waits for exclusive access to a session.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A handle that releases the lock when disposed.</returns>
    public async Task<IDisposable> AcquireAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        var gate = _locks.GetOrAdd(sessionId.Value, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        return new Releaser(gate);
    }

    private sealed class Releaser(SemaphoreSlim gate) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                gate.Release();
            }
        }
    }
}
