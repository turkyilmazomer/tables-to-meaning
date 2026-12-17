using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace TablesToMeaning.Api.IntegrationTests;

/// <summary>Exports over HTTP: file, media type, base IRI and the step 3 requirement for mapping and shapes.</summary>
public sealed class ExportEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Exports_the_ontology_as_owl_with_a_chosen_base_iri()
    {
        using var http = factory.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);

        using var response = await http.GetAsync(Url(guided, "?format=rdfXml&provenance=false&baseIri=https%3A%2F%2Fdata.example.com%2Fmusic%2F"), Token);
        var body = await response.Content.ReadAsStringAsync(Token);
        using var mapping = await http.GetAsync(Url(guided, "?artifact=mapping"), Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/rdf+xml");
        response.Content.Headers.ContentDisposition!.FileName.ShouldBe("chinook-ontology.rdf");
        body.ShouldStartWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        body.ShouldContain("rdf:about=\"https://data.example.com/music/Track\"");
        body.ShouldNotContain("vocab#provenance");
        mapping.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Exports_mapping_and_shapes_after_step_three_and_rejects_bad_requests()
    {
        using var http = factory.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "aero", Token);
        using (var auto = await http.PostAsync(new Uri($"/api/sessions/{guided.SessionId}/auto", UriKind.Relative), null, Token))
        {
            auto.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var mapping = await http.GetAsync(Url(guided, "?artifact=mapping&format=turtle"), Token);
        using var shapes = await http.GetAsync(Url(guided, "?artifact=shapes&format=jsonLd"), Token);
        using var ossie = await http.GetAsync(Url(guided, "?artifact=ossie"), Token);
        using var wren = await http.GetAsync(Url(guided, "?artifact=wren"), Token);
        using var badIri = await http.GetAsync(Url(guided, "?baseIri=urn%3Ax"), Token);
        using var badFormat = await http.GetAsync(Url(guided, "?format=csv"), Token);
        using var unknown = await http.GetAsync(new Uri("/api/sessions/not-a-session/export", UriKind.Relative), Token);

        mapping.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await mapping.Content.ReadAsStringAsync(Token)).ShouldContain("rr:TriplesMap");
        shapes.Content.Headers.ContentType!.MediaType.ShouldBe("application/ld+json");
        JsonDocument.Parse(await shapes.Content.ReadAsStringAsync(Token)).RootElement.ValueKind.ShouldBe(JsonValueKind.Array);
        ossie.Content.Headers.ContentDisposition!.FileName.ShouldBe("aero-ossie.yaml");
        (await ossie.Content.ReadAsStringAsync(Token)).ShouldStartWith("version: \"0.3.0.dev0\"\nname: aero\n");
        wren.Content.Headers.ContentDisposition!.FileName.ShouldBe("aero-wren.json");
        JsonDocument.Parse(await wren.Content.ReadAsStringAsync(Token)).RootElement.GetProperty("models").GetArrayLength().ShouldBe(10);
        badIri.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await badIri.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("title").GetString()!.ShouldContain("ends with / or #");
        badFormat.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static Uri Url(GuidedClient guided, string query) => new($"/api/sessions/{guided.SessionId}/export{query}", UriKind.Relative);
}
