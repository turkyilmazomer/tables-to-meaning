namespace TablesToMeaning.Application.UseCases;

/// <summary>Outcome of reading a session artifact.</summary>
public enum SessionQueryStatus
{
    /// <summary>The artifact is available.</summary>
    Found,

    /// <summary>No such session (or it expired).</summary>
    SessionNotFound,

    /// <summary>The pipeline has not produced the artifact yet.</summary>
    NotReady,

    /// <summary>The pipeline failed before producing the artifact.</summary>
    Failed,
}

/// <summary>Result of reading a session artifact.</summary>
/// <typeparam name="T">Artifact type.</typeparam>
/// <param name="Status">Outcome.</param>
/// <param name="Value">The artifact when <paramref name="Status"/> is <see cref="SessionQueryStatus.Found"/>.</param>
public sealed record SessionQueryResult<T>(SessionQueryStatus Status, T? Value)
    where T : class;
