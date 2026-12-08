using System.Net;

namespace TablesToMeaning.Api.IntegrationTests;

public sealed class SpaFallbackTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/")]
    [InlineData("/app")]
    [InlineData("/watch/abcdefgh12345678")]
    public async Task Client_routes_serve_the_spa_index(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldContain(ApiFactory.IndexMarker);
    }

    [Fact]
    public async Task Unknown_api_routes_return_404_instead_of_the_spa_index()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/does-not-exist", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
