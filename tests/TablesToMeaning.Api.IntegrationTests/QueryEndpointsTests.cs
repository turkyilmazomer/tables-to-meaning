using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Api.IntegrationTests;

/// <summary>Step 5 and 6 over HTTP: questions, free text with a key or the quota, Break it, and editing completed steps.</summary>
public sealed class QueryEndpointsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Key = "sk-test-never-stored";
    private const string RevenueSql = "SELECT ROUND({{metric:revenue}}, 2) AS revenue FROM InvoiceLine";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ScriptedLlm RevenueModel() => new(call => call switch
    {
        { IsLinking: true } => ScriptedLlm.Links(("revenue", "metric.revenue")),
        { SchemaOnly: true } => ScriptedLlm.Sql("SELECT SUM(Total) FROM Invoice"),
        _ => ScriptedLlm.Sql(RevenueSql),
    });

    [Fact]
    public async Task Questions_open_after_step_four_and_free_text_needs_a_key()
    {
        using var http = factory.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);

        using var early = await http.GetAsync(Url(guided, "/questions"), Token);
        await AutoAsync(http, guided);
        var questions = await guided.GetAsync("/questions", Token);
        using var free = await PostAsync(http, guided, "/query", new { question = "What is the revenue?", ablation = false }, null);
        using var tooLong = await PostAsync(http, guided, "/query", new { question = new string('x', 301) }, null);
        using var unknown = await PostAsync(http, guided, "/query", new { questionId = "nope" }, null);

        early.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        questions.GetProperty("questions").GetArrayLength().ShouldBe(11);
        questions.GetProperty("scenarios").GetArrayLength().ShouldBe(2);
        questions.GetProperty("freeText").GetProperty("serverModel").GetBoolean().ShouldBeFalse();
        free.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        tooLong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_user_key_answers_free_text_with_and_without_the_ontology_and_is_never_stored()
    {
        var factoryWithKey = new ScriptedLlmFactory(RevenueModel(), configured: false);
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<ILlmClientFactory>(factoryWithKey)));
        using var http = app.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        await AutoAsync(http, guided);

        using var response = await PostAsync(http, guided, "/query", new { question = "What is the total revenue?", ablation = true }, Key);
        var answer = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        var history = (await guided.GetAsync("/questions", Token)).GetProperty("history");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        answer.GetProperty("id").GetString().ShouldBe("q1");
        answer.GetProperty("ontology").GetProperty("freshness").GetString().ShouldBe("live");
        answer.GetProperty("ontology").GetProperty("trace").GetProperty("metricIds")[0].GetString().ShouldBe("revenue");
        answer.GetProperty("schemaOnly").GetProperty("trace").GetProperty("condition").GetString().ShouldBe("schemaOnly");
        history.GetArrayLength().ShouldBe(1);
        factoryWithKey.Keys.ShouldContain(Key);

        // Auto mode started the knowledge graph in the background; let it finish so no file of this session is still
        // being written, then read every file under the sessions root.
        await WaitForKnowledgeGraphAsync(guided);
        foreach (var file in Directory.EnumerateFiles(factory.SessionsRoot, "*", SearchOption.AllDirectories))
        {
            (await ReadSettledAsync(file)).ShouldNotContain(Key, Case.Sensitive, file);
        }
    }

    private static async Task WaitForKnowledgeGraphAsync(GuidedClient guided)
    {
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromMinutes(3);
        while ((await guided.GetAsync("/knowledge-graph", Token)).GetProperty("status").GetString() is not ("completed" or "failed"))
        {
            DateTimeOffset.UtcNow.ShouldBeLessThan(deadline, "the knowledge graph did not finish");
            await Task.Delay(TimeSpan.FromMilliseconds(200), Token);
        }
    }

    /// <summary>
    /// A file's text; other sessions' background work may replace a file (temporary files are moved into place) or hold
    /// it open for a moment, so a vanished file reads as empty and a busy one is read again shortly after.
    /// </summary>
    private static async Task<string> ReadSettledAsync(string file)
    {
        const int Attempts = 10;
        for (var attempt = 1; attempt < Attempts; attempt++)
        {
            try
            {
                return await File.ReadAllTextAsync(file, Token);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return string.Empty;
            }
            catch (IOException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
            }
        }

        return await File.ReadAllTextAsync(file, Token);
    }

    [Fact]
    public async Task The_server_model_answers_within_the_daily_quota()
    {
        using var app = factory.WithWebHostBuilder(builder => builder
            .UseSetting("QueryQuota:Enabled", "true")
            .UseSetting("QueryQuota:PerIpPerDay", "1")
            .ConfigureTestServices(services => services.AddSingleton<ILlmClientFactory>(new ScriptedLlmFactory(RevenueModel(), configured: true))));
        using var http = app.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        await AutoAsync(http, guided);

        using var first = await PostAsync(http, guided, "/query", new { question = "What is the total revenue?" }, null);
        using var second = await PostAsync(http, guided, "/query", new { question = "And again?" }, null);
        var freeText = (await guided.GetAsync("/questions", Token)).GetProperty("freeText");

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        freeText.GetProperty("serverModel").GetBoolean().ShouldBeTrue();
        freeText.GetProperty("remaining").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Break_it_recomputes_a_changed_metric_without_a_model_and_asks_for_one_otherwise()
    {
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<ILlmClientFactory>(new ScriptedLlmFactory(RevenueModel(), configured: false))));
        using var http = app.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        await AutoAsync(http, guided);
        using var asked = await PostAsync(http, guided, "/query", new { question = "What is the total revenue?" }, Key);
        var metric = new { label = "Revenue", grain = "InvoiceLine", expression = "SUM(InvoiceLine.Quantity)", format = "currency" };
        var name = new { label = "Sale Line", synonyms = Array.Empty<string>() };

        using var metricBreak = await PostAsync(http, guided, "/break", new { askedId = "q1", changes = new[] { new { step = "defineMetrics", targetId = "revenue", value = new { metric } } } }, null);
        using var relationshipBreak = await PostAsync(http, guided, "/break", new { askedId = "q1", changes = new[] { new { step = "nameConcepts", targetId = "InvoiceLine", value = new { name } } } }, null);
        using var invalid = await PostAsync(http, guided, "/break", new { askedId = "q1", changes = Array.Empty<object>() }, null);
        var recomputed = await metricBreak.Content.ReadFromJsonAsync<JsonElement>(Token);
        var needsModel = await relationshipBreak.Content.ReadFromJsonAsync<JsonElement>(Token);

        metricBreak.StatusCode.ShouldBe(HttpStatusCode.OK, recomputed.ToString());
        recomputed.GetProperty("after").GetProperty("freshness").GetString().ShouldBe("recomputed");
        recomputed.GetProperty("resultChanged").GetBoolean().ShouldBeTrue();
        recomputed.GetProperty("after").GetProperty("trace").GetProperty("result").GetProperty("rows")[0][0].GetDouble().ShouldBe(2240);
        needsModel.GetProperty("needsModel").GetBoolean().ShouldBeTrue();
        needsModel.GetProperty("after").ValueKind.ShouldBe(JsonValueKind.Null);
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Changing_a_completed_step_marks_later_decisions_until_they_are_dismissed()
    {
        using var http = factory.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        await AutoAsync(http, guided);

        var changed = await guided.DecideAsync(0, "Artist", JsonSerializer.SerializeToNode("enumeration")!, Token);
        var marked = (await guided.StepAsync(1, Token)).GetProperty("items").EnumerateArray().Single(item => item.GetProperty("targetId").GetString() == "Artist");
        using var dismissed = await http.PostAsync(Url(guided, "/steps/nameConcepts/marks/Artist/dismiss"), null, Token);
        var after = await dismissed.Content.ReadFromJsonAsync<JsonElement>(Token);

        changed.GetProperty("impact").EnumerateArray().Select(mark => (mark.GetProperty("step").GetString(), mark.GetProperty("targetId").GetString(), mark.GetProperty("kind").GetString()))
            .ShouldContain(("nameConcepts", "Artist", "review"));
        changed.GetProperty("impact").EnumerateArray().ShouldContain(mark => mark.GetProperty("targetId").GetString() == "Album.ArtistId");
        marked.GetProperty("mark").GetProperty("reason").GetString().ShouldBe("roleChanged");
        dismissed.StatusCode.ShouldBe(HttpStatusCode.OK);
        after.GetProperty("mark").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private static async Task AutoAsync(HttpClient http, GuidedClient guided)
    {
        using var response = await http.PostAsync(Url(guided, "/auto"), null, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient http, GuidedClient guided, string path, object body, string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Url(guided, path)) { Content = JsonContent.Create(body) };
        if (key is not null)
        {
            request.Headers.Add("X-Llm-Api-Key", key);
        }

        return await http.SendAsync(request, Token);
    }

    private static Uri Url(GuidedClient guided, string path) => new($"/api/sessions/{guided.SessionId}{path}", UriKind.Relative);
}
