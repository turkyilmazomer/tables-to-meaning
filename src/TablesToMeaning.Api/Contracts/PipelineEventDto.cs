using TablesToMeaning.Application.Pipeline;

namespace TablesToMeaning.Api.Contracts;

/// <summary>A pipeline event as sent over Server-Sent Events.</summary>
/// <param name="Sequence">Per-session sequence number.</param>
/// <param name="Type">Event name, for example <c>stage.started</c>.</param>
/// <param name="Stage">Stage, if any.</param>
/// <param name="Timestamp">When it happened.</param>
/// <param name="Artifact">Artifact name for <c>stage.artifact</c>.</param>
/// <param name="Counts">Artifact summary counts.</param>
/// <param name="Message">User-safe message.</param>
public sealed record PipelineEventDto(
    long Sequence,
    string Type,
    PipelineStage? Stage,
    DateTimeOffset Timestamp,
    string? Artifact,
    IReadOnlyDictionary<string, long>? Counts,
    string? Message)
{
    /// <summary>Maps an event.</summary>
    /// <param name="pipelineEvent">The event.</param>
    /// <returns>The DTO.</returns>
    public static PipelineEventDto From(PipelineEvent pipelineEvent) => new(
        pipelineEvent.Sequence,
        EventName(pipelineEvent.Kind),
        pipelineEvent.Stage,
        pipelineEvent.Timestamp,
        pipelineEvent.Artifact,
        pipelineEvent.Counts,
        pipelineEvent.Message);

    /// <summary>Returns the SSE event name for a kind.</summary>
    /// <param name="kind">The event kind.</param>
    /// <returns>The event name.</returns>
    public static string EventName(PipelineEventKind kind) => kind switch
    {
        PipelineEventKind.StageStarted => "stage.started",
        PipelineEventKind.StageArtifact => "stage.artifact",
        PipelineEventKind.StageCompleted => "stage.completed",
        PipelineEventKind.StageFailed => "stage.failed",
        PipelineEventKind.PipelineCompleted => "pipeline.completed",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown event kind."),
    };
}
