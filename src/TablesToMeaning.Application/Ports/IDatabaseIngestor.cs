using TablesToMeaning.Application.Ingest;

namespace TablesToMeaning.Application.Ports;

/// <summary>Validates a database file before anything reads it (format, integrity, size and table limits).</summary>
public interface IDatabaseIngestor
{
    /// <summary>Validates the database at <paramref name="databasePath"/>.</summary>
    /// <param name="databasePath">Path of the database file.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The validated database.</returns>
    /// <exception cref="DatabaseRejectedException">The file fails a check.</exception>
    Task<IngestedDatabase> IngestAsync(string databasePath, CancellationToken cancellationToken);
}
