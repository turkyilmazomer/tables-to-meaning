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

    [Fact]
    public async Task The_layers_of_a_sample_are_shown_side_by_side_without_a_session()
    {
        using var http = factory.CreateClient();

        var layers = await http.GetFromJsonAsync<JsonElement>("/api/layers/aero", Token);
        using var unknown = await http.GetAsync("/api/layers/sakila", Token);

        layers.GetProperty("title").GetString().ShouldBe("Aero");
        layers.GetProperty("documents").EnumerateArray().Select(document => document.GetProperty("layer").GetString()).ShouldBe(["schema", "owl", "ossie", "wren"]);
        var chain = layers.GetProperty("elements").EnumerateArray().Single(element => element.GetProperty("kind").GetString() == "chain").GetProperty("layers");
        chain.GetProperty("owl").GetProperty("support").GetString().ShouldBe("kept");
        chain.GetProperty("wren").GetProperty("support").GetString().ShouldBe("lost");
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("/chinook/Album")]
    [InlineData("/aero/data/ACT_STS/MNT")]
    [InlineData("/no-such-page")]
    public async Task Ontology_iris_and_unknown_paths_are_not_answered_with_the_start_page(string path)
    {
        using var http = factory.CreateClient();

        using var response = await http.GetAsync(path, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_browser_gets_a_page_for_an_unknown_address()
    {
        using var http = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/no-such-page");
        request.Headers.Accept.ParseAdd("text/html");

        using var response = await http.SendAsync(request, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/html");
        (await response.Content.ReadAsStringAsync(Token)).ShouldContain(ApiFactory.NotFoundMarker);
    }

    [Fact]
    public async Task The_vocabulary_address_points_to_its_documentation()
    {
        using var http = factory.CreateClient(new() { AllowAutoRedirect = false });

        using var response = await http.GetAsync("/vocab", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location?.ToString().ShouldEndWith("docs/vocabulary.md");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/app")]
    [InlineData("/example")]
    [InlineData("/layers")]
    [InlineData("/watch/abcdefgh12345678")]
    public async Task The_start_page_the_app_and_the_example_are_served_by_the_single_page_app(string path)
    {
        using var http = factory.CreateClient();

        using var response = await http.GetAsync(path, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/html");
    }
}
