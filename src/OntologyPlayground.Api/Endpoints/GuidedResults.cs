using System.Collections.Frozen;
using OntologyPlayground.Application.Guided;

namespace OntologyPlayground.Api.Endpoints;

/// <summary>Maps guided and AI operation results to HTTP results.</summary>
public static class GuidedResults
{
    private static readonly FrozenDictionary<GuidedOutcome, (string Title, int Status)> Failures = new Dictionary<GuidedOutcome, (string Title, int Status)>
    {
        [GuidedOutcome.SessionNotFound] = ("Session not found or expired.", StatusCodes.Status404NotFound),
        [GuidedOutcome.ItemNotFound] = ("No such item in this step.", StatusCodes.Status404NotFound),
        [GuidedOutcome.InvalidAnswer] = ("The answer is invalid.", StatusCodes.Status400BadRequest),
        [GuidedOutcome.NotReady] = ("The pipeline has not finished yet.", StatusCodes.Status409Conflict),
        [GuidedOutcome.StepReadOnly] = ("This step is completed and read-only.", StatusCodes.Status409Conflict),
        [GuidedOutcome.StepIncomplete] = ("Some items still need an answer.", StatusCodes.Status409Conflict),
        [GuidedOutcome.StepNotAvailable] = ("This step is not available yet.", StatusCodes.Status409Conflict),
        [GuidedOutcome.ProviderUnavailable] = ("No AI provider is configured.", StatusCodes.Status400BadRequest),
        [GuidedOutcome.QuotaExceeded] = ("No free questions are left today. Add your own key to keep asking.", StatusCodes.Status429TooManyRequests),
        [GuidedOutcome.ProviderFailed] = ("The AI provider could not be reached. Check the provider settings or your key.", StatusCodes.Status502BadGateway),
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

        var (title, status) = Failures[result.Outcome];
        return TypedResults.Problem(title: result.Message ?? title, statusCode: status);
    }

    /// <summary>Returns the default title of an outcome.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The title.</returns>
    public static string TitleOf(GuidedOutcome outcome) => Failures.TryGetValue(outcome, out var failure) ? failure.Title : outcome.ToString();

    /// <summary>Returns the 404 problem for unknown or expired sessions.</summary>
    /// <returns>The HTTP result.</returns>
    public static IResult SessionNotFound() =>
        TypedResults.Problem(title: Failures[GuidedOutcome.SessionNotFound].Title, statusCode: StatusCodes.Status404NotFound);
}
