using System.Globalization;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using TablesToMeaning.Api.Contracts;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Application.UseCases;
using TablesToMeaning.Infrastructure.Sqlite;

namespace TablesToMeaning.Api.Endpoints;

/// <summary>Session endpoints: create from a sample or an upload, stream pipeline events, read schema and ontology.</summary>
public static class SessionEndpoints
{
    private const string RetryAfterSeconds = "5";
    private const string UploadField = "file";

    /// <summary>Maps the <c>/api/sessions</c> endpoints.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The same route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapSessionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var sessions = endpoints.MapGroup($"{ApiFallbackEndpoints.ApiPrefix}/sessions");
        sessions.MapPost("/", CreateAsync).RequireRateLimiting(RateLimitSettings.SessionsPolicy);
        sessions.MapPost("/upload", UploadAsync).RequireRateLimiting(RateLimitSettings.SessionsPolicy);
        sessions.MapGet("/{sessionId}/events", EventsAsync);
        sessions.MapGet("/{sessionId}/schema", SchemaAsync);
        sessions.MapGet("/{sessionId}/ontology", OntologyAsync);
        return endpoints;
    }

    private static async Task<IResult> CreateAsync(
        CreateSessionRequest request,
        CreateSessionFromSample createSession,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var result = await createSession.ExecuteAsync(request.SampleId, cancellationToken);
        switch (result.Status)
        {
            case CreateSessionStatus.Created when result.SessionId is { } sessionId:
                return TypedResults.Accepted(
                    $"{ApiFallbackEndpoints.ApiPrefix}/sessions/{sessionId.Value}/events",
                    new CreateSessionResponse(sessionId.Value));
            case CreateSessionStatus.UnknownSample:
                return TypedResults.Problem(title: "Unknown sample.", detail: $"No sample with id '{request.SampleId}'.", statusCode: StatusCodes.Status400BadRequest);
            default:
                context.Response.Headers.RetryAfter = RetryAfterSeconds;
                return TypedResults.Problem(title: "Too many sessions are being prepared. Try again shortly.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    /// <summary>The Build path: a multipart upload with the database in the <c>file</c> field.</summary>
    private static async Task<IResult> UploadAsync(HttpContext context, CreateSessionFromUpload upload, IOptions<IngestOptions> limits, CancellationToken cancellationToken)
    {
        if (!context.Request.HasFormContentType)
        {
            return TypedResults.Problem(title: "Send the database as multipart form data in the file field.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (context.Request.ContentLength > limits.Value.MaxFileBytes + IngestOptions.BytesPerMegabyte)
        {
            return TooLarge(limits.Value);
        }

        IFormCollection form;
        try
        {
            form = await context.Request.ReadFormAsync(cancellationToken);
        }
        catch (InvalidDataException)
        {
            return TypedResults.Problem(title: "The upload could not be read as multipart form data.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (form.Files.GetFile(UploadField) is not { Length: > 0 } file)
        {
            return TypedResults.Problem(title: "Choose a SQLite database file to upload.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (file.Length > limits.Value.MaxFileBytes)
        {
            return TooLarge(limits.Value);
        }

        await using var content = file.OpenReadStream();
        var result = await upload.ExecuteAsync(content, cancellationToken);
        switch (result.Status)
        {
            case CreateSessionStatus.Created when result.SessionId is { } sessionId:
                return TypedResults.Accepted(
                    $"{ApiFallbackEndpoints.ApiPrefix}/sessions/{sessionId.Value}/events",
                    new UploadSessionResponse(sessionId.Value, result.EstimatedTriples, result.TripleLimit, result.WillTruncate));
            case CreateSessionStatus.Rejected:
                return TypedResults.Problem(title: result.Message ?? "The database was rejected.", statusCode: StatusCodes.Status400BadRequest);
            default:
                context.Response.Headers.RetryAfter = RetryAfterSeconds;
                return TypedResults.Problem(title: "Too many sessions are being prepared. Try again shortly.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private static ProblemHttpResult TooLarge(IngestOptions limits) => TypedResults.Problem(
        title: $"The database is larger than the {limits.MaxFileBytes / IngestOptions.BytesPerMegabyte} MB limit.",
        statusCode: StatusCodes.Status413PayloadTooLarge);

    private static async Task<IResult> EventsAsync(string sessionId, StreamSessionEvents streamEvents, CancellationToken cancellationToken)
    {
        if (!SessionId.TryParse(sessionId, out var id))
        {
            return SessionNotFound();
        }

        var events = await streamEvents.ExecuteAsync(id, cancellationToken);
        return events is null
            ? SessionNotFound()
            : TypedResults.ServerSentEvents(ToSseItems(events, cancellationToken));
    }

    private static async Task<IResult> SchemaAsync(string sessionId, GetSessionSchema getSchema, CancellationToken cancellationToken)
    {
        if (!SessionId.TryParse(sessionId, out var id))
        {
            return SessionNotFound();
        }

        var result = await getSchema.ExecuteAsync(id, cancellationToken);
        return ToResult(result, SchemaDto.From);
    }

    private static async Task<IResult> OntologyAsync(string sessionId, GetSessionOntology getOntology, CancellationToken cancellationToken)
    {
        if (!SessionId.TryParse(sessionId, out var id))
        {
            return SessionNotFound();
        }

        var result = await getOntology.ExecuteAsync(id, cancellationToken);
        return ToResult(result, OntologyDto.From);
    }

    private static IResult ToResult<T, TDto>(SessionQueryResult<T> result, Func<T, TDto> map)
        where T : class => result switch
        {
            { Status: SessionQueryStatus.Found, Value: { } value } => TypedResults.Ok(map(value)),
            { Status: SessionQueryStatus.NotReady } => TypedResults.Problem(
                title: "The pipeline has not produced this artifact yet.",
                statusCode: StatusCodes.Status409Conflict),
            { Status: SessionQueryStatus.Failed } => TypedResults.Problem(
                title: "The pipeline failed for this session. See its events for the reason.",
                statusCode: StatusCodes.Status422UnprocessableEntity),
            _ => SessionNotFound(),
        };

    private static ProblemHttpResult SessionNotFound() =>
        TypedResults.Problem(title: "Session not found or expired.", statusCode: StatusCodes.Status404NotFound);

    private static async IAsyncEnumerable<SseItem<PipelineEventDto>> ToSseItems(
        IAsyncEnumerable<PipelineEvent> events,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var pipelineEvent in events.WithCancellation(cancellationToken))
        {
            var dto = PipelineEventDto.From(pipelineEvent);
            yield return new SseItem<PipelineEventDto>(dto, dto.Type)
            {
                EventId = pipelineEvent.Sequence.ToString(CultureInfo.InvariantCulture),
            };
        }
    }
}
