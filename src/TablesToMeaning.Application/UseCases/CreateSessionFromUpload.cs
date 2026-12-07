using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.UseCases;

/// <summary>Result of an upload.</summary>
/// <param name="Status">Created, rejected (see <paramref name="Message"/>) or busy.</param>
/// <param name="SessionId">The new session when created.</param>
/// <param name="Message">Why the database was rejected (safe to show).</param>
/// <param name="EstimatedTriples">An upper bound of the knowledge graph's materialized triples.</param>
/// <param name="TripleLimit">The knowledge graph's triple limit.</param>
/// <param name="Error">The rejection as a code and parameters, for the UI.</param>
public sealed record UploadResult(CreateSessionStatus Status, SessionId? SessionId, string? Message, long EstimatedTriples, long TripleLimit, Errors.UserError? Error = null)
{
    /// <summary>Gets a value indicating whether the knowledge graph will stop at the limit.</summary>
    public bool WillTruncate => EstimatedTriples > TripleLimit;
}

/// <summary>
/// The Build path: creates a session from an uploaded SQLite file. The file is checked while the user waits (format,
/// integrity, virtual tables, table and row limits), so a rejection and a knowledge graph that will be truncated are
/// reported at upload time; a rejected file is deleted at once.
/// </summary>
public sealed class CreateSessionFromUpload(ISessionStore store, IDatabaseIngestor ingestor, IPipelineScheduler scheduler, KnowledgeGraphSettings knowledgeGraph)
{
    /// <summary>Creates the session.</summary>
    /// <param name="content">The uploaded file.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<UploadResult> ExecuteAsync(Stream content, CancellationToken cancellationToken)
    {
        var sessionId = SessionId.New();
        var workspace = await store.CreateFromUploadAsync(sessionId, content, cancellationToken);
        IngestedDatabase database;
        try
        {
            database = await ingestor.IngestAsync(workspace.DatabasePath, cancellationToken);
        }
        catch (DatabaseRejectedException exception)
        {
            await store.DeleteAsync(sessionId, cancellationToken);
            return new UploadResult(CreateSessionStatus.Rejected, null, exception.Message, 0, knowledgeGraph.MaxTriples, exception.Error);
        }

        if (!scheduler.TrySchedule(sessionId))
        {
            await store.DeleteAsync(sessionId, cancellationToken);
            return new UploadResult(CreateSessionStatus.Busy, null, null, database.EstimatedTriples, knowledgeGraph.MaxTriples);
        }

        return new UploadResult(CreateSessionStatus.Created, sessionId, null, database.EstimatedTriples, knowledgeGraph.MaxTriples);
    }
}
