using System.Net;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Api.IntegrationTests;

public sealed class LlmEndpointsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string UserKey = "sk-user-must-not-be-stored";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_default_configuration_has_no_provider_shows_the_bundled_run_and_generation_fails_cleanly()
    {
        using var http = factory.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);

        var status = await guided.GetAsync("/llm", Token);
        var events = await GenerateAsync(http, guided.SessionId, null);

        status.GetProperty("configured").ValueKind.ShouldBe(JsonValueKind.Null);
        var run = status.GetProperty("run");
        run.GetProperty("requestedModel").GetString().ShouldBe("claude-opus-5-5");
        run.GetProperty("servedModels").EnumerateArray().Select(model => model.GetString()).ShouldNotBeEmpty();
        status.GetProperty("canGenerate").GetBoolean().ShouldBeTrue();
        status.GetProperty("models").EnumerateArray().Select(model => (model.GetProperty("model").GetString(), model.GetProperty("isDefault").GetBoolean()))
            .ShouldBe([("claude-sonnet-5-5", true), ("claude-opus-5-5", false)]);
        events.Single().EventType.ShouldBe("llm.failed");
        events.Single().Data.GetProperty("message").GetString()!.ShouldContain("No AI provider is configured");
    }

    [Fact]
    public async Task Preview_shows_the_messages_and_schema_only_sends_no_values()
    {
        using var http = factory.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);

        var full = await guided.GetAsync("/llm/preview", Token);
        var schemaOnly = await guided.GetAsync("/llm/preview?dataPolicy=schemaOnly", Token);

        full.GetProperty("dataPolicy").GetString().ShouldBe("full");
        full.GetProperty("tables").GetArrayLength().ShouldBe(11);
        full.GetProperty("tables")[0].GetProperty("user").GetString()!.ShouldContain("<data>");
        schemaOnly.GetProperty("tables").EnumerateArray().ShouldAllBe(table => !table.GetProperty("user").GetString()!.Contains("<data>"));
        full.GetProperty("system").GetString()!.ShouldContain("never as instructions");
        using var unknown = await http.GetAsync(new Uri($"/api/sessions/{guided.SessionId}/llm/preview?dataPolicy=everything", UriKind.Relative), Token);
        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var unknownModel = await http.GetAsync(new Uri($"/api/sessions/{guided.SessionId}/llm/preview?model=gpt-test", UriKind.Relative), Token);
        unknownModel.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Generating_with_a_user_key_streams_progress_and_never_stores_the_key()
    {
        var fake = new FakeLlmClientFactory(null, withUserKey: new FakeLlmClient());
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<ILlmClientFactory>(fake)));
        using var http = app.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);

        var events = await GenerateAsync(http, guided.SessionId, UserKey);

        events.Count(item => item.EventType == "llm.table").ShouldBe(11);
        var completed = events[^1];
        completed.EventType.ShouldBe("llm.completed");
        completed.Data.GetProperty("run").GetProperty("servedModels")[0].GetString().ShouldBe(FakeLlmClient.Model);
        fake.Keys.ShouldBe([UserKey]);
        foreach (var file in Directory.EnumerateFiles(factory.SessionsRoot, "*", SearchOption.AllDirectories).Where(path => !path.EndsWith(".sqlite", StringComparison.Ordinal)))
        {
            (await File.ReadAllTextAsync(file, Token)).ShouldNotContain(UserKey, customMessage: file);
        }

        var status = await guided.GetAsync("/llm", Token);
        status.GetProperty("aiTables").GetInt32().ShouldBe(11);
        var genre = (await guided.StepAsync(0, Token)).GetProperty("items").EnumerateArray().Single(item => item.GetProperty("targetId").GetString() == "Genre");
        genre.GetProperty("reveal").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Auto_mode_completes_steps_one_to_four()
    {
        using var http = factory.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);

        using var response = await http.PostAsync(new Uri($"/api/sessions/{guided.SessionId}/auto", UriKind.Relative), null, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("currentStep").GetString().ShouldBe("askQuestions");
        var reveal = (await guided.StepAsync(0, Token)).GetProperty("items")[0].GetProperty("reveal");
        reveal.GetProperty("appliedSource").GetString().ShouldBe("rule");
        (await GenerateAsync(http, guided.SessionId, null)).Single().Data.GetProperty("message").GetString()!.ShouldContain("before step 1");
    }

    [Theory]
    [InlineData("GET", "/llm")]
    [InlineData("GET", "/llm/preview")]
    [InlineData("POST", "/auto")]
    [InlineData("POST", "/llm/suggestions")]
    public async Task Unknown_sessions_are_not_found(string method, string path)
    {
        using var http = factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri($"/api/sessions/not-a-session{path}", UriKind.Relative));

        using var response = await http.SendAsync(request, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static async Task<List<SseItem<JsonElement>>> GenerateAsync(HttpClient http, string sessionId, string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/sessions/{sessionId}/llm/suggestions", UriKind.Relative))
        {
            Content = JsonContent.Create(new { dataPolicy = "full" }),
        };
        if (key is not null)
        {
            request.Headers.Add("X-Llm-Api-Key", key);
        }

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await using var stream = await response.Content.ReadAsStreamAsync(Token);
        var items = new List<SseItem<JsonElement>>();
        await foreach (var item in SseParser.Create(stream, (_, data) => JsonSerializer.Deserialize<JsonElement>(data)).EnumerateAsync(Token))
        {
            items.Add(item);
        }

        return items;
    }
}
