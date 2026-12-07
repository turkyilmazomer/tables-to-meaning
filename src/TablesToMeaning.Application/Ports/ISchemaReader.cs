using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Application.Ports;

/// <summary>Reads tables, columns, keys and declared foreign keys.</summary>
public interface ISchemaReader
{
    /// <summary>Reads the schema of an ingested database.</summary>
    /// <param name="database">The validated database.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The schema with declared foreign keys only.</returns>
    Task<SchemaModel> ReadAsync(IngestedDatabase database, CancellationToken cancellationToken);
}
