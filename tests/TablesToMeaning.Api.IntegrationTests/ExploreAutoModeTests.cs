using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace TablesToMeaning.Api.IntegrationTests;

/// <summary>
/// Auto mode in Explore applies the walkthrough's answers, so the ready-made answers, prepared with the walkthrough's
/// ontology, are never marked as prepared with a different one.
/// </summary>
public sealed class ExploreAutoModeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("chinook")]
    [InlineData("northwind")]
    [InlineData("aero")]
    public async Task After_auto_mode_no_ready_made_answer_is_stale(string sampleId)
    {
        // Freshness depends on the ontology only; a one-triple limit stops the knowledge graph Auto mode starts at once,
        // so these tests do not compete for the CPU with the ones that need it.
        using var app = factory.WithWebHostBuilder(builder => builder.UseSetting("KnowledgeGraph:MaxTriples", "1"));
        using var http = app.CreateClient();
        var guided = await GuidedClient.StartAsync(http, sampleId, Token);
        using (var auto = await http.PostAsync(new Uri($"/api/sessions/{guided.SessionId}/auto", UriKind.Relative), null, Token))
        {
            auto.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var questions = (await guided.GetAsync("/questions", Token)).GetProperty("questions").EnumerateArray().Select(question => question.GetProperty("id").GetString()!).ToList();
        questions.ShouldNotBeEmpty();
        var stale = new List<string>();
        foreach (var id in questions)
        {
            using var response = await http.PostAsJsonAsync(new Uri($"/api/sessions/{guided.SessionId}/query", UriKind.Relative), new { questionId = id, ablation = true }, Token);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, id);
            var ontology = (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("ontology");
            if (ontology.GetProperty("freshness").GetString() == "stale")
            {
                stale.Add($"{id}: {ontology.GetProperty("changedElements")}");
            }
        }

        stale.ShouldBeEmpty(string.Join("; ", stale));
    }

    [Fact]
    public async Task Auto_mode_records_the_walkthrough_as_the_source_of_its_answers()
    {
        using var app = factory.WithWebHostBuilder(builder => builder.UseSetting("KnowledgeGraph:MaxTriples", "1"));
        using var http = app.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        using (var auto = await http.PostAsync(new Uri($"/api/sessions/{guided.SessionId}/auto", UriKind.Relative), null, Token))
        {
            auto.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var ontology = await http.GetFromJsonAsync<JsonElement>(new Uri($"/api/sessions/{guided.SessionId}/ontology", UriKind.Relative), Token);
        var invoiceLine = ontology.GetProperty("classes").EnumerateArray().First(candidate => candidate.GetProperty("id").GetString() == "InvoiceLine");
        invoiceLine.GetRawText().ShouldContain("Walkthrough answer applied by Auto mode", Case.Sensitive, invoiceLine.GetRawText());
    }
}
