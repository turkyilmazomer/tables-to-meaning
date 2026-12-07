namespace TablesToMeaning.Api.Contracts;

/// <summary>Request to start a session from a sample.</summary>
/// <param name="SampleId">The sample identifier.</param>
public sealed record CreateSessionRequest(string SampleId);

/// <summary>A created session.</summary>
/// <param name="SessionId">The session identifier.</param>
public sealed record CreateSessionResponse(string SessionId);

/// <summary>A session created from an upload.</summary>
/// <param name="SessionId">The session identifier.</param>
/// <param name="EstimatedTriples">An upper bound of the knowledge graph's materialized triples.</param>
/// <param name="TripleLimit">The knowledge graph's triple limit.</param>
/// <param name="WillTruncate">The knowledge graph will stop at the limit.</param>
/// <param name="Saved">The signed-in uploader's account keeps it.</param>
/// <param name="SaveError">Why it was not kept, for a signed-in uploader (code and parameters).</param>
public sealed record UploadSessionResponse(string SessionId, long EstimatedTriples, long TripleLimit, bool WillTruncate, bool Saved = false, TablesToMeaning.Application.Errors.UserError? SaveError = null);
