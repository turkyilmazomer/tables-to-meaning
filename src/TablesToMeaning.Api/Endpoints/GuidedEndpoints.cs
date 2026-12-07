using TablesToMeaning.Api.Contracts;
using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Application.UseCases;
using TablesToMeaning.Domain.Guided;

namespace TablesToMeaning.Api.Endpoints;

/// <summary>Guided flow endpoints: session overview, step items, decisions, suggestions and step completion.</summary>
public static class GuidedEndpoints
{
    /// <summary>Maps the guided endpoints under <c>/api/sessions/{sessionId}</c>.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The same route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapGuidedEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var session = endpoints.MapGroup($"{ApiFallbackEndpoints.ApiPrefix}/sessions/{{sessionId}}");
        session.MapGet("/", OverviewAsync);
        session.MapGet("/steps/{step}", StepAsync);
        session.MapPost("/steps/{step}/decisions", DecideAsync);
        session.MapPost("/steps/{step}/suggestions/{targetId}", RevealAsync);
        session.MapPost("/steps/{step}/complete", CompleteAsync);
        return endpoints;
    }

    private static async Task<IResult> OverviewAsync(string sessionId, GetSessionOverview overview, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id)
            ? ToResult(await overview.ExecuteAsync(id, cancellationToken), SessionOverviewDto.From)
            : NotFound();

    private static async Task<IResult> StepAsync(string sessionId, string step, GetStepItems getStep, CancellationToken cancellationToken) =>
        TryParse(sessionId, step, out var id, out var kind)
            ? ToResult(await getStep.ExecuteAsync(id, kind, cancellationToken), StepViewDto.From)
            : NotFound();

    private static async Task<IResult> DecideAsync(string sessionId, string step, DecisionRequest request, SubmitDecision submit, CancellationToken cancellationToken) =>
        TryParse(sessionId, step, out var id, out var kind)
            ? ToResult(await submit.ExecuteAsync(id, kind, request.TargetId, request.ToValue(), cancellationToken), StepItemDto.From)
            : NotFound();

    private static async Task<IResult> RevealAsync(string sessionId, string step, string targetId, RevealSuggestion reveal, CancellationToken cancellationToken) =>
        TryParse(sessionId, step, out var id, out var kind)
            ? ToResult(await reveal.ExecuteAsync(id, kind, Uri.UnescapeDataString(targetId), cancellationToken), StepItemDto.From)
            : NotFound();

    private static async Task<IResult> CompleteAsync(string sessionId, string step, CompleteStep complete, CancellationToken cancellationToken) =>
        TryParse(sessionId, step, out var id, out var kind)
            ? ToResult(await complete.ExecuteAsync(id, kind, cancellationToken), StepViewDto.From)
            : NotFound();

    private static bool TryParse(string sessionId, string step, out SessionId id, out GuidedStepKind kind)
    {
        kind = default;
        return SessionId.TryParse(sessionId, out id)
            && Enum.TryParse(step, ignoreCase: true, out kind)
            && Enum.IsDefined(kind);
    }

    private static IResult ToResult<T, TDto>(GuidedResult<T> result, Func<T, TDto> map)
        where T : class => GuidedResults.From(result, map);

    private static IResult NotFound() => GuidedResults.SessionNotFound();
}
