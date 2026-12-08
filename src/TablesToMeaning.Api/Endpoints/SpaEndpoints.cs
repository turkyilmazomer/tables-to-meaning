namespace TablesToMeaning.Api.Endpoints;

/// <summary>
/// The pages of the single-page app, the <c>ttm:</c> vocabulary address, and 404 for every other path. Ontology IRIs
/// such as <c>/chinook/Album</c> are identifiers, not pages: answering them with the start page would be misleading.
/// </summary>
public static class SpaEndpoints
{
    private const string IndexFile = "index.html";

    /// <summary>The client-side routes: the start page, the workspace, the example and an agent's watch page.</summary>
    private static readonly string[] Pages = ["/", "/app", "/example", "/watch/{watchId}"];

    /// <summary>Maps the app's pages to <c>index.html</c>, <c>/vocab</c> to its documentation and the rest to 404.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <param name="vocabularyUrl">Where the <c>ttm:</c> vocabulary is documented (<c>Ontology:VocabularyUrl</c>); without one, <c>/vocab</c> is 404 too.</param>
    /// <returns>The same route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapSpa(this IEndpointRouteBuilder endpoints, string? vocabularyUrl)
    {
        foreach (var page in Pages)
        {
            endpoints.MapFallbackToFile(page, IndexFile);
        }

        if (!string.IsNullOrWhiteSpace(vocabularyUrl))
        {
            endpoints.MapGet("/vocab", () => Results.Redirect(vocabularyUrl)).ExcludeFromDescription();
        }

        endpoints.MapFallback(() => Results.NotFound()).ExcludeFromDescription();
        return endpoints;
    }
}
