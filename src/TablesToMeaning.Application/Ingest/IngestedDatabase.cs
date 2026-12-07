namespace TablesToMeaning.Application.Ingest;

/// <summary>A database file that passed ingest checks and may be read.</summary>
/// <param name="Path">Path of the validated file.</param>
/// <param name="FileBytes">File size in bytes.</param>
/// <param name="TableCount">Number of user tables.</param>
/// <param name="TotalRows">Rows in all user tables.</param>
/// <param name="Cells">Rows times columns, summed over the user tables (an upper bound of the literal triples).</param>
public sealed record IngestedDatabase(string Path, long FileBytes, int TableCount, long TotalRows = 0, long Cells = 0)
{
    /// <summary>
    /// Gets an upper bound of the knowledge graph's materialized triples before any decision: one type triple per row
    /// and one triple per cell (columns that become relationships are counted as cells too).
    /// </summary>
    public long EstimatedTriples => TotalRows + Cells;
}
