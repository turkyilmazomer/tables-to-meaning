using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace TablesToMeaning.Api.IntegrationTests;

public sealed class SessionFlowTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly TimeSpan PipelineTimeout = TimeSpan.FromSeconds(60);

    [Theory]
    [InlineData("chinook", 11, 11)]
    [InlineData("northwind", 13, 13)]
    public async Task A_sample_session_streams_pipeline_events_then_serves_schema_and_ontology(string sampleId, int tables, int foreignKeys)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = factory.CreateClient();

        using var created = await client.PostAsJsonAsync(new Uri("/api/sessions", UriKind.Relative), new { sampleId }, cancellationToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var sessionId = (await created.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("sessionId").GetString()!;
        created.Headers.Location!.ToString().ShouldBe($"/api/sessions/{sessionId}/events");

        var events = await ReadEventsAsync(client, sessionId, cancellationToken);
        events.Select(e => e.Name).Distinct().ShouldBe(["stage.started", "stage.artifact", "stage.completed", "pipeline.completed"], ignoreOrder: true);
        events[^1].Name.ShouldBe("pipeline.completed");
        events.Where(e => e.Name == "stage.started").Select(e => e.Data.GetProperty("stage").GetString()).ShouldBe(
            ["ingest", "schema", "profile", "foreignKeyInference", "suggestions", "directMapping", "projection"]);

        var schema = await client.GetFromJsonAsync<JsonElement>(new Uri($"/api/sessions/{sessionId}/schema", UriKind.Relative), cancellationToken);
        schema.GetProperty("tables").GetArrayLength().ShouldBe(tables);
        schema.GetProperty("foreignKeys").GetArrayLength().ShouldBe(foreignKeys);
        var firstColumn = schema.GetProperty("tables")[0].GetProperty("columns")[0];
        firstColumn.GetProperty("profile").GetProperty("pattern").GetString().ShouldNotBeNull();

        var ontology = await client.GetFromJsonAsync<JsonElement>(new Uri($"/api/sessions/{sessionId}/ontology", UriKind.Relative), cancellationToken);
        ontology.GetProperty("baseIri").GetString().ShouldBe($"https://example.org/tables-to-meaning/{sampleId}/");
        ontology.GetProperty("classes").GetArrayLength().ShouldBe(tables);
        ontology.GetProperty("objectProperties").GetArrayLength().ShouldBe(foreignKeys);
        ontology.GetProperty("classes")[0].GetProperty("provenance").GetProperty("kind").GetString().ShouldBe("directMapping");
    }

    [Fact]
    public async Task Unknown_samples_are_rejected()
    {
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(new Uri("/api/sessions", UriKind.Relative), new { sampleId = "adventureworks" }, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
    }

    [Theory]
    [InlineData("not-a-session-id", "schema")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA", "schema")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA", "ontology")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA", "events")]
    [InlineData("..%2F..%2Fetc", "schema")]
    public async Task Unknown_or_malformed_session_ids_return_404(string sessionId, string resource)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri($"/api/sessions/{sessionId}/{resource}", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static async Task<List<ServerSentEvent>> ReadEventsAsync(HttpClient client, string sessionId, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(PipelineTimeout);

        await using var stream = await client.GetStreamAsync(new Uri($"/api/sessions/{sessionId}/events", UriKind.Relative), timeout.Token);
        var events = new List<ServerSentEvent>();
        await foreach (var item in System.Net.ServerSentEvents.SseParser.Create(stream).EnumerateAsync(timeout.Token))
        {
            events.Add(new ServerSentEvent(item.EventType, JsonDocument.Parse(item.Data).RootElement.Clone()));
        }

        return events;
    }

    private sealed record ServerSentEvent(string Name, JsonElement Data);
}
