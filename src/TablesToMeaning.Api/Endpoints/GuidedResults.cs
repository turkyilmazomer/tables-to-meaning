using System.Collections.Frozen;
using Microsoft.AspNetCore.Http.HttpResults;
using TablesToMeaning.Application.Errors;
using TablesToMeaning.Application.Guided;

namespace TablesToMeaning.Api.Endpoints;

/// <summary>Maps guided and AI operation results to HTTP results.</summary>
public static class GuidedResults
{
    /// <summary>Each failure's error code (its English text is in <see cref="UserErrors"/>) and HTTP status.</summary>
    private static readonly FrozenDictionary<GuidedOutcome, (string Code, int Status)> Failures = new Dictionary<GuidedOutcome, (string Code, int Status)>
    {
        [GuidedOutcome.SessionNotFound] = ("session.expired", StatusCodes.Status404NotFound),
        [GuidedOutcome.ItemNotFound] = ("outcome.itemNotFound", StatusCodes.Status404NotFound),
        [GuidedOutcome.InvalidAnswer] = ("outcome.invalidAnswer", StatusCodes.Status400BadRequest),
        [GuidedOutcome.NotReady] = ("outcome.notReady", StatusCodes.Status409Conflict),
        [GuidedOutcome.StepReadOnly] = ("outcome.stepReadOnly", StatusCodes.Status409Conflict),
        [GuidedOutcome.StepIncomplete] = ("outcome.stepIncomplete", StatusCodes.Status409Conflict),
        [GuidedOutcome.StepNotAvailable] = ("outcome.stepNotAvailable", StatusCodes.Status409Conflict),
        [GuidedOutcome.ProviderUnavailable] = ("outcome.providerUnavailable", StatusCodes.Status400BadRequest),
        [GuidedOutcome.QuotaExceeded] = ("quota.exceeded", StatusCodes.Status429TooManyRequests),
        [GuidedOutcome.ProviderFailed] = ("outcome.providerFailed", StatusCodes.Status502BadGateway),
    }.ToFrozenDictionary();

    /// <summary>Maps a result: 200 with the mapped value, or a problem with the outcome's status.</summary>
    /// <typeparam name="T">Value type.</typeparam>
    /// <typeparam name="TDto">DTO type.</typeparam>
    /// <param name="result">The result.</param>
    /// <param name="map">Maps the value to a DTO.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult From<T, TDto>(GuidedResult<T> result, Func<T, TDto> map)
        where T : class
    {
        if (result is { Outcome: GuidedOutcome.Ok, Value: { } value })
        {
            return TypedResults.Ok(map(value));
        }

        var (code, status) = Failures[result.Outcome];
        // A specific message without a code (for example an answer's validation) keeps its English text; the UI shows
        // the outcome's text only when there is no message at all.
        var error = result.Error ?? (result.Message is null ? UserError.Of(code) : null);
        return Problem(error, result.Message ?? UserErrors.Text(code, EmptyParameters), status);
    }

    /// <summary>A problem response with the error's code and parameters next to the English title.</summary>
    /// <param name="error">The coded error, or null for a message that has no code.</param>
    /// <param name="title">The English title.</param>
    /// <param name="status">The HTTP status.</param>
    /// <returns>The HTTP result.</returns>
    public static ProblemHttpResult Problem(UserError? error, string title, int status)
    {
        var extensions = error is null
            ? null
            : new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = error.Code, ["parameters"] = error.Parameters };
        return TypedResults.Problem(title: title, statusCode: status, extensions: extensions);
    }

    /// <summary>A problem response for a coded error, titled with its English text.</summary>
    /// <param name="error">The error.</param>
    /// <param name="status">The HTTP status.</param>
    /// <returns>The HTTP result.</returns>
    public static ProblemHttpResult Problem(UserError error, int status) => Problem(error, error.Text, status);

    /// <summary>Returns the default title of an outcome.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The title.</returns>
    public static string TitleOf(GuidedOutcome outcome) => Failures.TryGetValue(outcome, out var failure) ? UserErrors.Text(failure.Code, EmptyParameters) : outcome.ToString();

    /// <summary>Returns the 404 problem for unknown or expired sessions.</summary>
    /// <returns>The HTTP result.</returns>
    public static IResult SessionNotFound() => Problem(UserError.Of("session.expired"), StatusCodes.Status404NotFound);

    private static readonly IReadOnlyDictionary<string, string> EmptyParameters = new Dictionary<string, string>(StringComparer.Ordinal);
}
