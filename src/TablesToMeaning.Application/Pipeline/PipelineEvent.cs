namespace TablesToMeaning.Application.Pipeline;

/// <summary>Kinds of pipeline events (sent to clients as Server-Sent Events).</summary>
public enum PipelineEventKind
{
    /// <summary><c>stage.started</c>.</summary>
    StageStarted,

    /// <summary><c>stage.artifact</c>: a stage produced an artifact (with summary counts).</summary>
    StageArtifact,

    /// <summary><c>stage.completed</c>.</summary>
    StageCompleted,

    /// <summary><c>stage.failed</c>: the stage (and the run) failed; the message is user-safe.</summary>
    StageFailed,

    /// <summary><c>pipeline.completed</c>: all stages finished.</summary>
    PipelineCompleted,
}

/// <summary>An event emitted while a session's pipeline runs.</summary>
/// <param name="Sequence">Per-session sequence number, assigned when published (starts at 1).</param>
/// <param name="Kind">Event kind.</param>
/// <param name="Stage">The stage, or <see langword="null"/> for run-level events.</param>
/// <param name="Timestamp">When the event happened.</param>
/// <param name="Artifact">Artifact name for <see cref="PipelineEventKind.StageArtifact"/>.</param>
/// <param name="Counts">Summary counts for the artifact (for example tables, classes).</param>
/// <param name="Message">Optional user-safe message.</param>
public sealed record PipelineEvent(
    long Sequence,
    PipelineEventKind Kind,
    PipelineStage? Stage,
    DateTimeOffset Timestamp,
    string? Artifact = null,
    IReadOnlyDictionary<string, long>? Counts = null,
    string? Message = null)
{
    /// <summary>Gets a value indicating whether this event ends the run.</summary>
    public bool IsTerminal => Kind is PipelineEventKind.PipelineCompleted or PipelineEventKind.StageFailed;
}
