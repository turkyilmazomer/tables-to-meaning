using TablesToMeaning.Api.Contracts;
using TablesToMeaning.Application.UseCases;

namespace TablesToMeaning.Api.Endpoints;

/// <summary>Sample database endpoints.</summary>
public static class SampleEndpoints
{
    /// <summary>Maps <c>GET /api/samples</c>.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The same route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapSampleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"{ApiFallbackEndpoints.ApiPrefix}/samples", (ListSamples listSamples) =>
            TypedResults.Ok(listSamples.Execute().Select(SampleDto.From).ToList()));
        return endpoints;
    }
}
