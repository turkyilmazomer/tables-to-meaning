using TablesToMeaning.Application.Usage;

namespace TablesToMeaning.Application.Ports;

/// <summary>Where the anonymous usage counts are kept between restarts.</summary>
public interface IUsageStore
{
    /// <summary>Reads the stored days.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The days (empty when nothing is stored).</returns>
    Task<IReadOnlyList<UsageDay>> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Stores the days.</summary>
    /// <param name="days">The days.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    Task SaveAsync(IReadOnlyList<UsageDay> days, CancellationToken cancellationToken);
}
