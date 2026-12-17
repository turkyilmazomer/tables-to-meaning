using TablesToMeaning.Application.Errors;
using TablesToMeaning.Application.Layers;

namespace TablesToMeaning.Api.Endpoints;

/// <summary>One sample as a schema, an ontology and the semantic layers of other tools, side by side.</summary>
public static class LayerEndpoints
{
    /// <summary>Maps <c>GET /api/layers/{sampleId}</c>.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The same route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapLayerEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"{ApiFallbackEndpoints.ApiPrefix}/layers/{{sampleId}}", LayersAsync);
        return endpoints;
    }

    private static async Task<IResult> LayersAsync(string sampleId, LayerService layers, CancellationToken cancellationToken) =>
        await layers.GetAsync(sampleId, cancellationToken) is { } view
            ? TypedResults.Ok(view)
            : GuidedResults.Problem(UserError.Of("session.unknownSample"), StatusCodes.Status404NotFound);
}
