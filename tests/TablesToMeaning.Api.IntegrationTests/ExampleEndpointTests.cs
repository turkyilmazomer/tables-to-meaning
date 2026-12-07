using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace TablesToMeaning.Api.IntegrationTests;

public sealed class ExampleEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_example_shows_a_samples_ontology_and_prepared_answers_without_a_session()
    {
        using var http = factory.CreateClient();

        var example = await http.GetFromJsonAsync<JsonElement>("/api/example/chinook", Token);
        using var unknown = await http.GetAsync("/api/example/sakila", Token);

        example.GetProperty("title").GetString().ShouldBe("Chinook");
        example.GetProperty("ontology").GetProperty("classes").GetArrayLength().ShouldBe(10);
        var answers = example.GetProperty("answers");
        answers.GetArrayLength().ShouldBeInRange(1, 4);
        answers[0].GetProperty("ontology").GetProperty("trace").GetProperty("result").GetProperty("rows").GetArrayLength().ShouldBeGreaterThan(0);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/app")]
    [InlineData("/example")]
    public async Task The_start_page_the_app_and_the_example_are_served_by_the_single_page_app(string path)
    {
        using var http = factory.CreateClient();

        using var response = await http.GetAsync(path, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/html");
    }
}
