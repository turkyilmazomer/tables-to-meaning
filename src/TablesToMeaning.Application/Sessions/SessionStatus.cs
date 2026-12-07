namespace TablesToMeaning.Application.Sessions;

/// <summary>Lifecycle of a session's pipeline run.</summary>
public enum SessionStatus
{
    /// <summary>Created and waiting for the pipeline.</summary>
    Pending,

    /// <summary>The pipeline is running.</summary>
    Running,

    /// <summary>The pipeline finished and all artifacts are available.</summary>
    Completed,

    /// <summary>The pipeline failed.</summary>
    Failed,
}
