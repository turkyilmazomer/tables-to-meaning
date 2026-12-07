using TablesToMeaning.Api.Contracts;
using TablesToMeaning.Application.Querying;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Application.UseCases;
using TablesToMeaning.Domain.Guided;

namespace TablesToMeaning.Api.Endpoints;

/// <summary>Step 5 and 6 endpoints: questions, answers with query traces, Break it, and impact marks.</summary>
public static class QueryEndpoints
{
    private const string UnknownClient = "unknown";

    /// <summary>Maps the endpoints under <c>/api/sessions/{sessionId}</c>.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The same route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapQueryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var session = endpoints.MapGroup($"{ApiFallbackEndpoints.ApiPrefix}/sessions/{{sessionId}}");
        session.MapGet("/questions", ListAsync);
        session.MapPost("/query", AskAsync).RequireRateLimiting(RateLimitSettings.QueriesPolicy);
        session.MapPost("/break", BreakAsync).RequireRateLimiting(RateLimitSettings.QueriesPolicy);
        session.MapPost("/steps/{step}/marks/{targetId}/dismiss", DismissAsync);
        return endpoints;
    }

    private static async Task<IResult> ListAsync(string sessionId, HttpContext context, ListQuestions list, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id)
            ? GuidedResults.From(await list.ExecuteAsync(id, ClientAddress(context), cancellationToken), view => view)
            : GuidedResults.SessionNotFound();

    private static async Task<IResult> AskAsync(string sessionId, AskRequest request, HttpContext context, AskQuestion ask, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id)
            ? GuidedResults.From(await ask.ExecuteAsync(id, request, Access(context), cancellationToken), answer => answer)
            : GuidedResults.SessionNotFound();

    private static async Task<IResult> BreakAsync(string sessionId, BreakRequest request, HttpContext context, RunBreakIt run, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id)
            ? GuidedResults.From(await run.ExecuteAsync(id, request, Access(context), cancellationToken), view => view)
            : GuidedResults.SessionNotFound();

    private static async Task<IResult> DismissAsync(string sessionId, string step, string targetId, DismissImpactMark dismiss, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id) && Enum.TryParse<GuidedStepKind>(step, ignoreCase: true, out var kind) && Enum.IsDefined(kind)
            ? GuidedResults.From(await dismiss.ExecuteAsync(id, kind, Uri.UnescapeDataString(targetId), cancellationToken), StepItemDto.From)
            : GuidedResults.SessionNotFound();

    /// <summary>The key header (never stored or logged) and the client's address after the trusted forwarded headers.</summary>
    private static ModelAccess Access(HttpContext context) =>
        new(context.Request.Headers[LlmEndpoints.UserKeyHeader].FirstOrDefault(), ClientAddress(context));

    private static string ClientAddress(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? UnknownClient;
}
