namespace TablesToMeaning.Application.Sessions;

/// <summary>A session's isolated workspace.</summary>
/// <param name="Id">Session identifier.</param>
/// <param name="SampleId">Sample the session was created from, if any.</param>
/// <param name="DatabasePath">Path of the session's private copy of the database.</param>
/// <param name="CreatedAt">Creation time (drives the time-to-live).</param>
/// <param name="Status">Pipeline status.</param>
public sealed record SessionWorkspace(
    SessionId Id,
    string? SampleId,
    string DatabasePath,
    DateTimeOffset CreatedAt,
    SessionStatus Status);
