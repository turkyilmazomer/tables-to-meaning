using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using TablesToMeaning.Api.Contracts;
using TablesToMeaning.Application.Agent;
using TablesToMeaning.Application.Errors;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Querying;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Api.Endpoints;

/// <summary>What the watch page shows: the sample, its ontology graph and the agent's answers so far.</summary>
/// <param name="Title">The sample.</param>
/// <param name="Description">What it holds.</param>
/// <param name="Ontology">The walkthrough ontology.</param>
/// <param name="Answers">The answers, oldest first.</param>
public sealed record WatchDto(string Title, string Description, OntologyDto Ontology, IReadOnlyList<AnswerView> Answers);

/// <summary>A new connection code (shown once).</summary>
/// <param name="Code">The code.</param>
public sealed record AgentCodeDto(string Code);

/// <summary>Whether a session has a connection code.</summary>
/// <param name="Active">It has one.</param>
/// <param name="CanBuild">The code lets the assistant make decisions in steps 1 to 4.</param>
public sealed record AgentCodeStatusDto(bool Active, bool CanBuild);

/// <summary>What a new connection code allows.</summary>
/// <param name="CanBuild">The assistant may also make decisions in steps 1 to 4 (otherwise it reads and queries only).</param>
public sealed record AgentCodeRequest(bool CanBuild);

/// <summary>
/// The app's side of the MCP tools: connection codes for a session, the live answers of an agent in a session, and the
/// read-only watch page of a sample context.
/// </summary>
public static class AgentEndpoints
{
    private const string AnswerEvent = "answer";
    private const string DecisionEvent = "decision";
    private const string ReadyEvent = "ready";

    /// <summary>Maps the endpoints.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The same route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapAgentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var session = endpoints.MapGroup($"{ApiFallbackEndpoints.ApiPrefix}/sessions/{{sessionId}}/agent");
        session.MapGet("/code", CodeStatusAsync);
        session.MapPost("/code", CreateCodeAsync).RequireRateLimiting(RateLimitSettings.SessionsPolicy);
        session.MapDelete("/code", RevokeCodeAsync);
        session.MapGet("/events", SessionEventsAsync);
        var watch = endpoints.MapGroup($"{ApiFallbackEndpoints.ApiPrefix}/watch/{{watchId}}");
        watch.MapGet("/", WatchAsync);
        watch.MapGet("/events", WatchEvents);
        return endpoints;
    }

    private static async Task<IResult> CodeStatusAsync(string sessionId, IAgentConnectionStore codes, ISessionStore store, CancellationToken cancellationToken)
    {
        if (await FindAsync(sessionId, store, cancellationToken) is not { } id)
        {
            return GuidedResults.SessionNotFound();
        }

        var status = await codes.GetStatusAsync(id, cancellationToken);
        return TypedResults.Ok(new AgentCodeStatusDto(status.Active, status.CanBuild));
    }

    /// <summary>Creates a code; the body (optional) says whether the assistant may also build: without one, it reads and queries only.</summary>
    private static async Task<IResult> CreateCodeAsync(string sessionId, HttpRequest request, IAgentConnectionStore codes, ISessionStore store, AgentSettings settings, AgentContexts contexts, CancellationToken cancellationToken)
    {
        if (!settings.Enabled)
        {
            return GuidedResults.Problem(UserError.Of("agent.disabled"), StatusCodes.Status404NotFound);
        }

        if (await FindAsync(sessionId, store, cancellationToken) is not { } id)
        {
            return GuidedResults.SessionNotFound();
        }

        // A new code replaces the old one: contexts opened with the old code close too, so what it allowed ends at once.
        var code = await codes.CreateAsync(id, (await ReadRequestAsync(request, cancellationToken)).CanBuild, cancellationToken);
        contexts.CloseSession(id);
        return TypedResults.Ok(new AgentCodeDto(code));
    }

    private static async Task<IResult> RevokeCodeAsync(string sessionId, IAgentConnectionStore codes, ISessionStore store, AgentContexts contexts, CancellationToken cancellationToken)
    {
        if (await FindAsync(sessionId, store, cancellationToken) is not { } id)
        {
            return GuidedResults.SessionNotFound();
        }

        await codes.RevokeAsync(id, cancellationToken);
        contexts.CloseSession(id);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> SessionEventsAsync(string sessionId, ISessionStore store, AgentActivityFeed feed, CancellationToken cancellationToken) =>
        await FindAsync(sessionId, store, cancellationToken) is { } id
            ? TypedResults.ServerSentEvents(ToSse(feed.SubscribeAsync(AgentActivityFeed.SessionKey(id), cancellationToken), cancellationToken))
            : GuidedResults.SessionNotFound();

    private static async Task<IResult> WatchAsync(string watchId, AgentToolService tools, CancellationToken cancellationToken) =>
        await tools.WatchAsync(watchId, cancellationToken) is var (context, world)
            ? TypedResults.Ok(new WatchDto(world.Title, world.Description, OntologyDto.From(world.World.Ontology), context.Answers()))
            : GuidedResults.Problem(UserError.Of("agent.contextExpired"), StatusCodes.Status404NotFound);

    private static IResult WatchEvents(string watchId, AgentContexts contexts, AgentActivityFeed feed, CancellationToken cancellationToken) =>
        contexts.FindByWatch(watchId) is null
            ? GuidedResults.Problem(UserError.Of("agent.contextExpired"), StatusCodes.Status404NotFound)
            : TypedResults.ServerSentEvents(ToSse(feed.SubscribeAsync(AgentActivityFeed.WatchKey(watchId), cancellationToken), cancellationToken));

    private static async Task<AgentCodeRequest> ReadRequestAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength is null or 0 || !request.HasJsonContentType())
        {
            return new AgentCodeRequest(false);
        }

        try
        {
            return await request.ReadFromJsonAsync<AgentCodeRequest>(cancellationToken) ?? new AgentCodeRequest(false);
        }
        catch (System.Text.Json.JsonException)
        {
            return new AgentCodeRequest(false);
        }
    }

    private static async Task<SessionId?> FindAsync(string sessionId, ISessionStore store, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id) && await store.FindAsync(id, cancellationToken) is not null ? id : null;

    /// <summary>
    /// A <c>ready</c> event first, once the subscription is registered: the response starts at once (headers flushed), and
    /// a page knows that every event from then on will reach it. Then one <c>answer</c> event per added or updated answer
    /// and one <c>decision</c> event per decision or completed step of the assistant.
    /// </summary>
    private static async IAsyncEnumerable<SseItem<object>> ToSse(IAsyncEnumerable<object> activity, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var subscription = activity.GetAsyncEnumerator(cancellationToken);
        var next = subscription.MoveNextAsync();
        yield return new SseItem<object>(new { }, ReadyEvent);
        while (await next)
        {
            yield return new SseItem<object>(subscription.Current, subscription.Current is AgentDecisionActivity ? DecisionEvent : AnswerEvent);
            next = subscription.MoveNextAsync();
        }
    }
}
