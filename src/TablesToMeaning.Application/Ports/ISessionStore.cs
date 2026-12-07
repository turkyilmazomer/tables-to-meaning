using TablesToMeaning.Application.Samples;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Ports;

/// <summary>Per-session isolated storage (one folder per session).</summary>
public interface ISessionStore
{
    /// <summary>Creates a session workspace holding a private copy of a sample database.</summary>
    /// <param name="sessionId">The new session identifier.</param>
    /// <param name="sample">The sample to copy.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The workspace.</returns>
    Task<SessionWorkspace> CreateFromSampleAsync(SessionId sessionId, SampleInfo sample, CancellationToken cancellationToken);

    /// <summary>Creates a session workspace from an uploaded database (no sample).</summary>
    /// <param name="sessionId">The new session identifier.</param>
    /// <param name="content">The uploaded file.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The workspace.</returns>
    Task<SessionWorkspace> CreateFromUploadAsync(SessionId sessionId, Stream content, CancellationToken cancellationToken);

    /// <summary>Deletes a session and its files (an upload that failed its checks).</summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    Task DeleteAsync(SessionId sessionId, CancellationToken cancellationToken);

    /// <summary>Finds a session workspace.</summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The workspace, or <see langword="null"/> when it does not exist (or has expired).</returns>
    Task<SessionWorkspace?> FindAsync(SessionId sessionId, CancellationToken cancellationToken);

    /// <summary>Updates the pipeline status of a session.</summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="status">The new status.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the status is stored.</returns>
    Task SetStatusAsync(SessionId sessionId, SessionStatus status, CancellationToken cancellationToken);

    /// <summary>Stores a JSON artifact.</summary>
    /// <typeparam name="T">Artifact type.</typeparam>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="artifact">Which artifact.</param>
    /// <param name="value">The value to store.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the artifact is stored.</returns>
    Task WriteArtifactAsync<T>(SessionId sessionId, SessionArtifact artifact, T value, CancellationToken cancellationToken);

    /// <summary>Reads a JSON artifact.</summary>
    /// <typeparam name="T">Artifact type.</typeparam>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="artifact">Which artifact.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The artifact, or <see langword="null"/> when it has not been produced.</returns>
    Task<T?> ReadArtifactAsync<T>(SessionId sessionId, SessionArtifact artifact, CancellationToken cancellationToken)
        where T : class;

    /// <summary>Stores a text artifact (for example Turtle).</summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="artifact">Which artifact.</param>
    /// <param name="content">The text.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the artifact is stored.</returns>
    Task WriteTextArtifactAsync(SessionId sessionId, SessionArtifact artifact, string content, CancellationToken cancellationToken);

    /// <summary>Reads a text artifact.</summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="artifact">Which artifact.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The text, or <see langword="null"/> when it has not been produced.</returns>
    Task<string?> ReadTextArtifactAsync(SessionId sessionId, SessionArtifact artifact, CancellationToken cancellationToken);

    /// <summary>Deletes sessions created before <paramref name="cutoff"/>.</summary>
    /// <param name="cutoff">Sessions created earlier than this are deleted.</param>
    /// <param name="keep">Sessions never deleted this way (those an account keeps).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The deleted session identifiers.</returns>
    Task<IReadOnlyList<SessionId>> DeleteCreatedBeforeAsync(DateTimeOffset cutoff, IReadOnlySet<SessionId> keep, CancellationToken cancellationToken);
}
