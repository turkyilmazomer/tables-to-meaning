using TablesToMeaning.Api.Contracts;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Application.UseCases;

namespace TablesToMeaning.Api.Endpoints;

/// <summary>Step 4 metric helpers and the knowledge graph: status, quality panel, "Why?", instances and artifacts.</summary>
public static class KnowledgeGraphEndpoints
{
    private const string TurtleContentType = "text/turtle; charset=utf-8";

    /// <summary>Maps the endpoints under <c>/api/sessions/{sessionId}</c>.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The same route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapKnowledgeGraphEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var session = endpoints.MapGroup($"{ApiFallbackEndpoints.ApiPrefix}/sessions/{{sessionId}}");
        session.MapPost("/metrics/check", CheckMetricAsync);
        session.MapPost("/metrics", AddMetricAsync);
        session.MapGet("/knowledge-graph", StatusAsync);
        session.MapGet("/quality", QualityAsync);
        session.MapGet("/inferences/{tripleId}/why", WhyAsync);
        session.MapGet("/instances/{classId}", InstancesAsync);
        session.MapGet("/artifacts/{name}", ArtifactAsync);
        return endpoints;
    }

    private static async Task<IResult> CheckMetricAsync(string sessionId, MetricCheckRequest request, CheckMetric check, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id)
            ? GuidedResults.From(await check.ExecuteAsync(id, request.Grain ?? string.Empty, request.Expression ?? string.Empty, cancellationToken), MetricCheckDto.From)
            : GuidedResults.SessionNotFound();

    private static async Task<IResult> AddMetricAsync(string sessionId, MetricValueDto request, AddMetric add, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id)
            ? GuidedResults.From(await add.ExecuteAsync(id, request.ToValue(), cancellationToken), StepItemDto.From)
            : GuidedResults.SessionNotFound();

    private static async Task<IResult> StatusAsync(string sessionId, GetKnowledgeGraph status, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id)
            ? GuidedResults.From(await status.ExecuteAsync(id, cancellationToken), KnowledgeGraphDto.From)
            : GuidedResults.SessionNotFound();

    private static async Task<IResult> QualityAsync(string sessionId, GetQualityReport quality, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id)
            ? GuidedResults.From(await quality.ExecuteAsync(id, cancellationToken), QualityReportDto.From)
            : GuidedResults.SessionNotFound();

    private static async Task<IResult> WhyAsync(string sessionId, string tripleId, ExplainInference explain, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id)
            ? GuidedResults.From(await explain.ExecuteAsync(id, tripleId, cancellationToken), WhyDto.From)
            : GuidedResults.SessionNotFound();

    private static async Task<IResult> InstancesAsync(string sessionId, string classId, GetInstances instances, CancellationToken cancellationToken) =>
        SessionId.TryParse(sessionId, out var id)
            ? GuidedResults.From(await instances.ExecuteAsync(id, Uri.UnescapeDataString(classId), cancellationToken), InstanceGraphDto.From)
            : GuidedResults.SessionNotFound();

    private static async Task<IResult> ArtifactAsync(string sessionId, string name, GetKnowledgeGraphArtifact artifact, CancellationToken cancellationToken)
    {
        if (!SessionId.TryParse(sessionId, out var id))
        {
            return GuidedResults.SessionNotFound();
        }

        var result = await artifact.ExecuteAsync(id, name, cancellationToken);
        return result.Value is { } text ? TypedResults.Text(text, TurtleContentType) : GuidedResults.From(result, value => value);
    }
}
