namespace OntologyPlayground.Application.Guided;

/// <summary>Outcome of a guided operation.</summary>
public enum GuidedOutcome
{
    /// <summary>Success.</summary>
    Ok,

    /// <summary>No such session (or it expired).</summary>
    SessionNotFound,

    /// <summary>The pipeline has not finished yet.</summary>
    NotReady,

    /// <summary>The step is not reached yet or not implemented.</summary>
    StepNotAvailable,

    /// <summary>The step is completed and read-only.</summary>
    StepReadOnly,

    /// <summary>No such item in the step.</summary>
    ItemNotFound,

    /// <summary>The answer is invalid; see the message.</summary>
    InvalidAnswer,

    /// <summary>Some items are still unanswered.</summary>
    StepIncomplete,

    /// <summary>No AI provider is configured and the user gave no key.</summary>
    ProviderUnavailable,

    /// <summary>The free-text quota is used up for today.</summary>
    QuotaExceeded,

    /// <summary>The AI provider failed or could not be reached.</summary>
    ProviderFailed,
}

/// <summary>Result of a guided operation.</summary>
/// <typeparam name="T">Value type.</typeparam>
/// <param name="Outcome">Outcome.</param>
/// <param name="Value">Value on success.</param>
/// <param name="Message">User-safe message for failures.</param>
public sealed record GuidedResult<T>(GuidedOutcome Outcome, T? Value, string? Message = null)
    where T : class;

/// <summary>Factory methods for <see cref="GuidedResult{T}"/>.</summary>
public static class GuidedResult
{
    /// <summary>Creates a success result.</summary>
    /// <typeparam name="T">Value type.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The result.</returns>
    public static GuidedResult<T> Success<T>(T value)
        where T : class => new(GuidedOutcome.Ok, value);

    /// <summary>Creates a failure result.</summary>
    /// <typeparam name="T">Value type.</typeparam>
    /// <param name="outcome">The outcome.</param>
    /// <param name="message">Optional message.</param>
    /// <returns>The result.</returns>
    public static GuidedResult<T> Failure<T>(GuidedOutcome outcome, string? message = null)
        where T : class => new(outcome, null, message);
}
