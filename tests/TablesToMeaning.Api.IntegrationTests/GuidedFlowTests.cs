using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TablesToMeaning.Api.IntegrationTests;

public sealed class GuidedFlowTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly Dictionary<(int Step, string Target), JsonNode> Chinook = GuidedClient.WalkthroughAnswers("chinook");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Following_the_Chinook_walkthrough_matches_every_item_and_shapes_the_ontology()
    {
        using var http = factory.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);

        var pending = (await guided.StepAsync(0, Token)).GetProperty("items")[0];
        pending.GetProperty("reveal").ValueKind.ShouldBe(JsonValueKind.Null);

        int[] expectedTotals = [11, 10, 10, 3];
        for (var step = 0; step < GuidedClient.Steps.Length; step++)
        {
            await guided.AnswerStepAsync(step, Chinook, null, Token);
            var counter = (await guided.StepAsync(step, Token)).GetProperty("counter");
            counter.GetProperty("basis").GetString().ShouldBe("walkthrough");
            counter.GetProperty("matched").GetInt32().ShouldBe(expectedTotals[step], GuidedClient.Steps[step]);
            counter.GetProperty("compared").GetInt32().ShouldBe(expectedTotals[step]);
        }

        var overview = await guided.GetAsync(string.Empty, Token);
        overview.GetProperty("currentStep").GetString().ShouldBe("askQuestions");
        overview.GetProperty("hasWalkthrough").GetBoolean().ShouldBeTrue();

        var ontology = await http.GetFromJsonAsync<JsonElement>(new Uri($"/api/sessions/{guided.SessionId}/ontology", UriKind.Relative), Token);
        var classes = ontology.GetProperty("classes").EnumerateArray().ToList();
        classes.Count.ShouldBe(10);
        classes.Single(c => c.GetProperty("id").GetString() == "MediaType").GetProperty("label").GetString().ShouldBe("File Format");
        ontology.GetProperty("objectProperties").EnumerateArray().Select(p => p.GetProperty("id").GetString())
            .ShouldContain("Employee.reportsToChain");
        ontology.GetProperty("metrics").EnumerateArray().Select(metric => (metric.GetProperty("label").GetString(), Math.Round(metric.GetProperty("value").GetDouble(), 2)))
            .ShouldBe([("Average Invoice Value", 5.65), ("Revenue", 2328.6), ("Tracks Sold", 2240)], ignoreOrder: true);
    }

    [Fact]
    public async Task Making_InvoiceLine_a_link_table_leaves_the_walkthrough_with_a_no_note_item()
    {
        using var http = factory.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);

        var step1 = await guided.AnswerStepAsync(0, Chinook, new() { ["InvoiceLine"] = JsonValue.Create("linkTable") }, Token);
        var invoiceLine = step1["InvoiceLine"].GetProperty("reveal");
        invoiceLine.GetProperty("walkthrough").GetProperty("match").GetProperty("isMatch").GetBoolean().ShouldBeFalse();
        var warning = invoiceLine.GetProperty("warnings")[0];
        warning.GetProperty("kind").GetString().ShouldBe("droppedAttributes");
        warning.GetProperty("columns").EnumerateArray().Select(c => c.GetString()).ShouldBe(["InvoiceLineId", "UnitPrice", "Quantity"]);

        (await guided.StepAsync(1, Token)).GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("targetId").GetString()).ShouldNotContain("InvoiceLine");
        await guided.AnswerStepAsync(1, Chinook, null, Token);

        var step3Targets = (await guided.StepAsync(2, Token)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("targetId").GetString()).ToList();
        step3Targets.ShouldContain("InvoiceLine");
        step3Targets.ShouldNotContain("InvoiceLine.InvoiceId");
        step3Targets.ShouldNotContain("InvoiceLine.TrackId");

        var linkItem = await guided.DecideAsync(2, "InvoiceLine", JsonNode.Parse("""{"name":"includesTrack","direction":"forward","characteristics":[],"inferChain":false,"inverse":null}""")!, Token);
        linkItem.GetProperty("kind").GetString().ShouldBe("linkTable");
        linkItem.GetProperty("reveal").GetProperty("walkthrough").GetProperty("available").GetBoolean().ShouldBeFalse();
        linkItem.GetProperty("firstAnswerMatched").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task ReportsTo_without_the_indirect_chain_fails_the_characteristics_field()
    {
        using var http = factory.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        await guided.AnswerStepAsync(0, Chinook, null, Token);
        await guided.AnswerStepAsync(1, Chinook, null, Token);

        var item = await guided.DecideAsync(2, "Employee.ReportsTo", JsonNode.Parse("""{"name":"reportsTo","direction":"forward","characteristics":["functional"],"inferChain":false,"inverse":null}""")!, Token);

        var match = item.GetProperty("reveal").GetProperty("walkthrough").GetProperty("match");
        match.GetProperty("isMatch").GetBoolean().ShouldBeFalse();
        var fields = match.GetProperty("fields").EnumerateArray().ToDictionary(f => f.GetProperty("field").GetString()!);
        fields["name"].GetProperty("matched").GetBoolean().ShouldBeTrue();
        fields["direction"].GetProperty("matched").GetBoolean().ShouldBeTrue();
        fields["characteristics"].GetProperty("matched").GetBoolean().ShouldBeFalse();
        fields["characteristics"].GetProperty("missing").EnumerateArray().Select(m => m.GetString()).ShouldBe(["InferChain"]);
        item.GetProperty("firstAnswerMatched").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Explanations_note_labels_the_user_did_not_choose()
    {
        using var http = factory.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        await guided.AnswerStepAsync(0, Chinook, null, Token);
        await guided.AnswerStepAsync(1, Chinook, new() { ["MediaType"] = JsonNode.Parse("""{"label":"Media Type","description":null,"synonyms":[]}""")! }, Token);

        var item = await guided.DecideAsync(2, "Track.MediaTypeId", Chinook[(2, "Track.MediaTypeId")], Token);

        var assumption = item.GetProperty("reveal").GetProperty("walkthrough").GetProperty("assumptions").EnumerateArray().Single();
        assumption.GetProperty("targetId").GetString().ShouldBe("MediaType");
        assumption.GetProperty("expected").GetString().ShouldBe("File Format");
        assumption.GetProperty("actual").GetString().ShouldBe("Media Type");
    }

    [Theory]
    [InlineData("/steps/classifyTables/complete", HttpStatusCode.Conflict)]
    [InlineData("/steps/nameConcepts/complete", HttpStatusCode.Conflict)]
    [InlineData("/steps/unknownStep/complete", HttpStatusCode.NotFound)]
    [InlineData("/steps/classifyTables/suggestions/NoSuchTable", HttpStatusCode.NotFound)]
    public async Task Guided_errors_map_to_status_codes(string path, HttpStatusCode expected)
    {
        using var http = factory.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);

        using var response = await http.PostAsync(new Uri($"/api/sessions/{guided.SessionId}{path}", UriKind.Relative), null, Token);

        response.StatusCode.ShouldBe(expected);
    }
}
