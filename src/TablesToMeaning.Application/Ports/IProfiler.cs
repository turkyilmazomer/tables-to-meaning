using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Application.Ports;

/// <summary>Computes column value statistics.</summary>
public interface IProfiler
{
    /// <summary>Profiles every column of every table.</summary>
    /// <param name="database">The validated database.</param>
    /// <param name="schema">Its schema.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>One profile per table, in schema order.</returns>
    Task<IReadOnlyList<TableProfile>> ProfileAsync(IngestedDatabase database, SchemaModel schema, CancellationToken cancellationToken);
}
