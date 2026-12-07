using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TablesToMeaning.Api.IntegrationTests;

/// <summary>Step 4 metric endpoints and the knowledge graph built once step 3 is completed.</summary>
public sealed class KnowledgeGraphEndpointsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly TimeSpan BuildTimeout = TimeSpan.FromSeconds(90);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Completing_step_three_builds_the_chinook_knowledge_graph_with_an_explained_reporting_chain()
    {
        using var http = factory.CreateClient();
        var guided = await StartThroughStepThreeAsync(http, "chinook");

        var state = await WaitForBuildAsync(guided);
        var quality = await guided.GetAsync("/quality", Token);
        var employees = await guided.GetAsync("/instances/Employee", Token);

        state.GetProperty("status").GetString().ShouldBe("completed");
        state.GetProperty("assertedTriples").GetInt64().ShouldBe(79_151);
        state.GetProperty("inferredTriples").GetInt64().ShouldBe(8_727);
        state.GetProperty("stages").GetArrayLength().ShouldBe(5);
        quality.GetProperty("warnings").GetInt32().ShouldBe(1);
        quality.GetProperty("groups")[0].GetProperty("inferredFromData").GetBoolean().ShouldBeTrue();
        employees.GetProperty("nodes").GetArrayLength().ShouldBe(8);
        var inferred = employees.GetProperty("edges").EnumerateArray().Where(edge => edge.GetProperty("inferred").GetBoolean()).ToList();
        inferred.Count.ShouldBe(12);

        var transitive = inferred.First(edge => edge.GetProperty("ruleId").GetString() == "prp-trp");
        var why = await guided.GetAsync($"/inferences/{transitive.GetProperty("tripleId").GetString()}/why", Token);
        why.GetProperty("rule").GetString().ShouldBe("prp-trp");
        why.GetProperty("premises").EnumerateArray().Select(premise => premise.GetProperty("origin").GetString()).ShouldBe(["inferred", "inferred", "ontology"]);
        why.GetProperty("premises")[2].GetProperty("decision").GetProperty("targetId").GetString().ShouldBe("Employee.ReportsTo");
        why.GetProperty("labels").EnumerateObject().Select(label => label.Value.GetString()).ShouldContain("Andrew Adams");

        using var mapping = await http.GetAsync(new Uri($"/api/sessions/{guided.SessionId}/artifacts/mapping.ttl", UriKind.Relative), Token);
        mapping.Content.Headers.ContentType!.MediaType.ShouldBe("text/turtle");
        (await mapping.Content.ReadAsStringAsync(Token)).ShouldContain("rr:TriplesMap");
        using var unknown = await http.GetAsync(new Uri($"/api/sessions/{guided.SessionId}/artifacts/secrets.txt", UriKind.Relative), Token);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var missing = await http.GetAsync(new Uri($"/api/sessions/{guided.SessionId}/inferences/nope/why", UriKind.Relative), Token);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Northwind_quality_lists_fifty_one_warnings_with_the_walkthrough_note_on_unshipped_orders()
    {
        using var http = factory.CreateClient();
        var guided = await StartThroughStepThreeAsync(http, "northwind");
        await WaitForBuildAsync(guided);

        var quality = await guided.GetAsync("/quality", Token);

        quality.GetProperty("violations").GetInt32().ShouldBe(0);
        quality.GetProperty("warnings").GetInt32().ShouldBe(51);
        var shipped = quality.GetProperty("groups").EnumerateArray().Single(group => group.GetProperty("column").GetString() == "ShippedDate");
        shipped.GetProperty("count").GetInt32().ShouldBe(21);
        shipped.GetProperty("note").GetString().ShouldNotBeNull().ShouldContain("not been shipped yet");
    }

    [Fact]
    public async Task Metrics_are_checked_answered_and_added_through_the_guard()
    {
        using var http = factory.CreateClient();
        var guided = await StartThroughStepThreeAsync(http, "chinook");

        var check = await PostAsync(http, guided, "/metrics/check", new JsonObject { ["grain"] = "InvoiceLine", ["expression"] = "SUM(InvoiceLine.UnitPrice * InvoiceLine.Quantity)" });
        var refused = await PostAsync(http, guided, "/metrics/check", new JsonObject { ["grain"] = "InvoiceLine", ["expression"] = "SUM(InvoiceLine.Quantity); DROP TABLE Track" });
        var step = await guided.StepAsync(3, Token);
        var answered = await guided.DecideAsync(3, "revenue", JsonNode.Parse("""{"label":"Revenue","grain":"Invoice","expression":"SUM(Invoice.Total)","format":"currency"}""")!, Token);
        var added = await PostAsync(http, guided, "/metrics", JsonNode.Parse("""{"label":"Customers","grain":"Customer","expression":"COUNT(*)","format":"number"}""")!);
        using var invalid = await http.PostAsJsonAsync(new Uri($"/api/sessions/{guided.SessionId}/metrics", UriKind.Relative), JsonNode.Parse("""{"label":"Bad","grain":"Customer","expression":"Customer.Nope","format":"number"}"""), Token);

        Math.Round(check.GetProperty("value").GetDouble(), 2).ShouldBe(2328.6);
        check.GetProperty("sql").GetString()!.ShouldStartWith("SELECT (");
        refused.GetProperty("error").GetString().ShouldBe("Write a single expression without ';'.");
        step.GetProperty("items").GetArrayLength().ShouldBe(3);
        step.GetProperty("items")[0].GetProperty("metric").GetProperty("choices").GetArrayLength().ShouldBe(2);
        Math.Round(answered.GetProperty("answer").GetProperty("metric").GetProperty("result").GetDouble(), 2).ShouldBe(2328.6);
        answered.GetProperty("firstAnswerMatched").GetBoolean().ShouldBeFalse();
        answered.GetProperty("reveal").GetProperty("walkthrough").GetProperty("match").GetProperty("fields")[1].GetProperty("matched").GetBoolean().ShouldBeTrue();
        added.GetProperty("targetId").GetString().ShouldBe("custom-1");
        added.GetProperty("answer").GetProperty("metric").GetProperty("result").GetDouble().ShouldBe(59);
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("GET", "/knowledge-graph")]
    [InlineData("GET", "/quality")]
    [InlineData("GET", "/instances/Employee")]
    [InlineData("GET", "/inferences/abc/why")]
    [InlineData("GET", "/artifacts/mapping.ttl")]
    [InlineData("POST", "/metrics/check")]
    [InlineData("POST", "/metrics")]
    public async Task Unknown_sessions_are_not_found(string method, string path)
    {
        using var http = factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri($"/api/sessions/not-a-session{path}", UriKind.Relative));
        if (method == "POST")
        {
            request.Content = JsonContent.Create(new { grain = "x", expression = "COUNT(*)", label = "x", format = "number" });
        }

        using var response = await http.SendAsync(request, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Before_step_three_the_graph_is_not_started_and_the_quality_panel_is_not_ready()
    {
        using var http = factory.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);

        (await guided.GetAsync("/knowledge-graph", Token)).GetProperty("status").GetString().ShouldBe("notStarted");
        using var quality = await http.GetAsync(new Uri($"/api/sessions/{guided.SessionId}/quality", UriKind.Relative), Token);
        quality.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    private static async Task<GuidedClient> StartThroughStepThreeAsync(HttpClient http, string sampleId)
    {
        var guided = await GuidedClient.StartAsync(http, sampleId, Token);
        var walkthrough = GuidedClient.WalkthroughAnswers(sampleId);
        for (var step = 0; step < 3; step++)
        {
            await guided.AnswerStepAsync(step, walkthrough, null, Token);
        }

        return guided;
    }

    private static async Task<JsonElement> WaitForBuildAsync(GuidedClient guided)
    {
        var deadline = DateTime.UtcNow + BuildTimeout;
        while (true)
        {
            var state = await guided.GetAsync("/knowledge-graph", Token);
            var status = state.GetProperty("status").GetString();
            if (status is "completed" or "failed" || DateTime.UtcNow > deadline)
            {
                status.ShouldBe("completed", state.GetProperty("message").ToString());
                return state;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), Token);
        }
    }

    private static async Task<JsonElement> PostAsync(HttpClient http, GuidedClient guided, string path, JsonNode body)
    {
        using var response = await http.PostAsJsonAsync(new Uri($"/api/sessions/{guided.SessionId}{path}", UriKind.Relative), body, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
    }
}
