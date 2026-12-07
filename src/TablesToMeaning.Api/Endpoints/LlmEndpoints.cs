using System.Net.ServerSentEvents;
using System.Threading.Channels;
using TablesToMeaning.Api.Contracts;
using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Application.UseCases;
using TablesToMeaning.Domain.Suggestions;

namespace TablesToMeaning.Api.Endpoints;

/// <summary>AI suggestion endpoints and Auto mode.</summary>
public static class LlmEndpoints
{
    /// <summary>Header carrying a key the user brings; used for one request only, never stored or logged.</summary>
    public const string UserKeyHeader = "X-Llm-Api-Key";

    /// <summary>Maps the endpoints under <c>/api/sessions/{sessionId}</c>.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The same route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapLlmEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var session = endpoints.MapGroup($"{ApiFallbackEndpoints.ApiPrefix}/sessions/{{sessionId}}");
        session.MapGet("/llm", StatusAsync);
        session.MapGet("/llm/preview", PreviewAsync);
        session.MapPost("/llm/suggestions", Generate);
        session.MapPost("/auto", AutoAsync);
        return endpoints;
    }

    private static async Task<IResult> StatusAsync(string sessionId, GetLlmStatus status, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id)
            ? GuidedResults.From(await status.ExecuteAsync(id, cancellationToken), LlmStatusDto.From)
            : GuidedResults.SessionNotFound();

    private static async Task<IResult> PreviewAsync(string sessionId, string? dataPolicy, string? model, PreviewLlmPayload preview, CancellationToken cancellationToken)
    {
        if (!SessionId.TryParse(sessionId, out var id))
        {
            return GuidedResults.SessionNotFound();
        }

        if (!TryParsePolicy(dataPolicy, out var policy))
        {
            return TypedResults.Problem(title: "Unknown data policy; use full or schemaOnly.", statusCode: StatusCodes.Status400BadRequest);
        }

        return GuidedResults.From(await preview.ExecuteAsync(id, policy, model, cancellationToken), LlmPreviewDto.From);
    }

    private static bool TryParsePolicy(string? value, out LlmDataPolicy policy)
    {
        policy = LlmDataPolicy.Full;
        return string.IsNullOrEmpty(value)
            || (Enum.TryParse(value, ignoreCase: true, out policy) && Enum.IsDefined(policy));
    }

    private static async Task<IResult> AutoAsync(string sessionId, RunAutoMode auto, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id)
            ? GuidedResults.From(await auto.ExecuteAsync(id, cancellationToken), SessionOverviewDto.From)
            : GuidedResults.SessionNotFound();

    /// <summary>Streams progress as Server-Sent Events while the generation runs inside this request.</summary>
    private static IResult Generate(
        string sessionId,
        GenerateSuggestionsRequest? request,
        HttpContext context,
        GenerateLlmSuggestions generate,
        CancellationToken cancellationToken)
    {
        if (!SessionId.TryParse(sessionId, out var id))
        {
            return GuidedResults.SessionNotFound();
        }

        var userKey = context.Request.Headers[UserKeyHeader].FirstOrDefault();
        var channel = Channel.CreateUnbounded<SseItem<LlmEventDto>>(new UnboundedChannelOptions { SingleReader = true });
        var run = new RunRequest(id, request?.DataPolicy ?? LlmDataPolicy.Full, userKey, request?.Model);
        _ = RunAsync(generate, run, channel.Writer, cancellationToken);
        return TypedResults.ServerSentEvents(channel.Reader.ReadAllAsync(cancellationToken));
    }

    private static async Task RunAsync(
        GenerateLlmSuggestions generate,
        RunRequest run,
        ChannelWriter<SseItem<LlmEventDto>> writer,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await generate.ExecuteAsync(
                run.Id,
                run.Policy,
                run.UserKey,
                run.Model,
                progress => writer.WriteAsync(Item(LlmEventDto.From(progress)), cancellationToken).AsTask(),
                cancellationToken);
            var final = result.Outcome == GuidedOutcome.Ok
                ? new LlmEventDto("llm.completed", null, 0, 0, null, 0, null, LlmRunDto.From(result.Value))
                : new LlmEventDto("llm.failed", null, 0, 0, null, 0, result.Message ?? GuidedResults.TitleOf(result.Outcome), null);
            await writer.WriteAsync(Item(final), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await writer.WriteAsync(Item(new LlmEventDto("llm.failed", null, 0, 0, null, 0, "The AI provider could not be reached. Check the provider settings or your key.", null)), CancellationToken.None);
        }
        finally
        {
            writer.TryComplete();
        }
    }

    private static SseItem<LlmEventDto> Item(LlmEventDto dto) => new(dto, dto.Type);

    /// <summary>What one generation request asks for; the user key lives only as long as the request.</summary>
    private sealed record RunRequest(SessionId Id, LlmDataPolicy Policy, string? UserKey, string? Model);
}
