namespace TablesToMeaning.Api.Endpoints;

/// <summary>
/// Keeps unknown <c>/api/*</c> routes from falling through to the SPA's <c>index.html</c>.
/// </summary>
public static class ApiFallbackEndpoints
{
    /// <summary>Route prefix shared by all API endpoints.</summary>
    public const string ApiPrefix = "/api";

    /// <summary>Maps a catch-all under <c>/api</c> that returns 404 for unknown API routes.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The same route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapApiFallback(this IEndpointRouteBuilder endpoints)
    {
        endpoints.Map($"{ApiPrefix}/{{**path}}", () => Results.NotFound())
            .ExcludeFromDescription();

        return endpoints;
    }
}
