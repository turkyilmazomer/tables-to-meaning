using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TablesToMeaning.Api.IntegrationTests;

/// <summary>Building an ontology through MCP: a code that allows building, the build tools, the app's live view and a read-only code.</summary>
public sealed class McpBuildTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly string[] BuildSteps = ["classifyTables", "nameConcepts", "defineRelationships", "defineMetrics"];
    private static readonly string[] Record = ["Record"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private WebApplicationFactory<Program> App() => factory.WithWebHostBuilder(builder => builder.UseSetting("KnowledgeGraph:MaxTriples", "1"));

    [Fact]
    public async Task An_assistant_with_a_build_code_goes_through_steps_one_to_four_and_the_app_sees_each_decision()
    {
        using var app = App();
        using var http = app.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        var code = await CreateCodeAsync(http, guided.SessionId, canBuild: true);
        using var events = await http.GetAsync($"/api/sessions/{guided.SessionId}/agent/events", HttpCompletionOption.ResponseHeadersRead, Token);
        await using var stream = await events.Content.ReadAsStreamAsync(Token);
        var live = SseParser.Create(stream).EnumerateAsync(Token).GetAsyncEnumerator(Token);
        (await live.MoveNextAsync()).ShouldBeTrue();
        var firstDecision = live.MoveNextAsync();
        var mcp = await new McpHttp(http).InitializeAsync(Token);

        var opened = await mcp.CallAsync("open_session", new { connectionCode = code }, Token);
        var context = opened.Json.GetProperty("context").GetString()!;
        var status = await mcp.CallAsync("get_build_status", new { context }, Token);
        var earlyQuery = await mcp.CallAsync("get_ontology", new { context }, Token);
        foreach (var step in BuildSteps)
        {
            await DecideEveryItemAsync(mcp, context, step);
            var completed = await mcp.CallAsync("complete_step", new { context, step }, Token);
            completed.IsError.ShouldBeFalse(completed.Text);
        }

        var ontology = await mcp.CallAsync("get_ontology", new { context }, Token);
        var classified = await guided.GetAsync("/steps/classifyTables", Token);
        var codeStatus = await http.GetFromJsonAsync<JsonElement>($"/api/sessions/{guided.SessionId}/agent/code", Token);

        opened.Json.GetProperty("appNote").GetString().ShouldNotBeNull().ShouldContain("build");
        status.Json.GetProperty("currentStep").GetString().ShouldBe("classifyTables");
        earlyQuery.Text.ShouldContain("agent.stepsIncomplete");
        (await firstDecision.AsTask().WaitAsync(TimeSpan.FromSeconds(30), Token)).ShouldBeTrue();
        live.Current.EventType.ShouldBe("decision");
        live.Current.Data.ShouldContain("\"step\":\"classifyTables\"");
        ontology.Json.GetProperty("concepts").GetArrayLength().ShouldBeGreaterThan(5);
        var items = classified.GetProperty("items").EnumerateArray().ToList();
        items.ShouldAllBe(item => item.GetProperty("byAssistant").GetBoolean());
        items.ShouldAllBe(item => item.GetProperty("status").GetString() == "decided" && item.GetProperty("firstAnswerMatched").ValueKind == JsonValueKind.Null);
        classified.GetProperty("counter").GetProperty("compared").GetInt32().ShouldBe(0);
        classified.GetProperty("counter").GetProperty("skipped").GetInt32().ShouldBe(0);
        codeStatus.GetProperty("canBuild").GetBoolean().ShouldBeTrue();
        new[] { opened.Text, status.Text, ontology.Text }.ShouldAllBe(text => !text.Contains(code, StringComparison.Ordinal) && !text.Contains(guided.SessionId, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_read_only_code_cannot_decide_and_a_bad_decision_is_refused_with_its_reason()
    {
        using var app = App();
        using var http = app.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        var mcp = await new McpHttp(http).InitializeAsync(Token);
        var buildContext = (await mcp.CallAsync("open_session", new { connectionCode = await CreateCodeAsync(http, guided.SessionId, canBuild: true) }, Token)).Json.GetProperty("context").GetString()!;

        var badRole = await mcp.CallAsync("submit_decision", new { context = buildContext, step = "classifyTables", item = "Album", decision = new { role = "table" } }, Token);
        var noLabel = await mcp.CallAsync("submit_decision", new { context = buildContext, step = "nameConcepts", item = "Album", decision = new { synonyms = Record } }, Token);
        var notCurrent = await mcp.CallAsync("complete_step", new { context = buildContext, step = "classifyTables" }, Token);
        (await http.PostAsync($"/api/sessions/{guided.SessionId}/auto", null, Token)).EnsureSuccessStatusCode();
        var readOnlyContext = (await mcp.CallAsync("open_session", new { connectionCode = await CreateCodeAsync(http, guided.SessionId, canBuild: false) }, Token)).Json.GetProperty("context").GetString()!;
        var refused = await mcp.CallAsync("get_step", new { context = readOnlyContext, step = "classifyTables" }, Token);
        var oldBuildCode = await mcp.CallAsync("get_build_status", new { context = buildContext }, Token);

        badRole.Text.ShouldContain("agent.invalidDecision");
        badRole.Text.ShouldContain("role must be concept, linkTable or valueList");
        noLabel.Text.ShouldContain("label is required");
        notCurrent.Text.ShouldContain("agent.invalidDecision");
        refused.Text.ShouldContain("agent.readOnlyCode");
        oldBuildCode.Text.ShouldContain("agent.codeInvalid");
    }

    private static async Task<string> CreateCodeAsync(HttpClient http, string sessionId, bool canBuild)
    {
        using var created = await http.PostAsJsonAsync($"/api/sessions/{sessionId}/agent/code", new { canBuild }, Token);
        return (await created.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("code").GetString()!;
    }

    /// <summary>Submits the rules' suggestion for every item without a decision.</summary>
    private static async Task DecideEveryItemAsync(McpHttp mcp, string context, string step)
    {
        var view = await mcp.CallAsync("get_step", new { context, step }, Token);
        view.IsError.ShouldBeFalse(view.Text);
        view.Json.GetProperty("task").GetString().ShouldNotBeNullOrWhiteSpace();
        foreach (var item in view.Json.GetProperty("items").EnumerateArray().Where(item => !item.GetProperty("decided").GetBoolean()))
        {
            var decision = item.GetProperty("suggestion").GetProperty("decision");
            var submitted = await mcp.CallAsync("submit_decision", new { context, step, item = item.GetProperty("id").GetString(), decision }, Token);
            submitted.IsError.ShouldBeFalse(submitted.Text);
            submitted.Json.GetProperty("matchesSuggestion").GetBoolean().ShouldBeTrue();
        }
    }
}
