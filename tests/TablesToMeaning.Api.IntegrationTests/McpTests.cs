using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Client;

namespace TablesToMeaning.Api.IntegrationTests;

/// <summary>The MCP tools over HTTP: samples without a code, sessions with one, the live view, limits and the Origin rule.</summary>
public sealed class McpTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string RevenueSql = "SELECT ROUND({{metric:revenue}}, 2) AS revenue FROM InvoiceLine";
    private const string RevenueQuestion = "What is the total revenue?";

    private static readonly string[] Revenue = ["metric.revenue"];
    private static readonly string[] TrackAndGenre = ["Track", "Genre"];
    private static readonly string[] Unknown = ["Nope"];
    private static readonly string[] TrackOnly = ["Track"];
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A host whose hidden sample sessions build a tiny knowledge graph, so opening a sample is quick.</summary>
    private WebApplicationFactory<Program> App(params (string Key, string Value)[] settings) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("KnowledgeGraph:MaxTriples", "1");
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }
        });

    [Fact]
    public async Task The_tools_say_when_and_in_which_order_to_call_them()
    {
        using var app = App();
        var mcp = await new McpHttp(app.CreateClient()).InitializeAsync(Token);

        var tools = await mcp.ListToolsAsync(Token);

        tools.EnumerateArray().Select(tool => tool.GetProperty("name").GetString()).ShouldBe(
            ["open_sample", "open_session", "get_ontology", "find_paths", "get_values", "run_query", "get_build_status", "get_step", "submit_decision", "check_metric", "complete_step"],
            ignoreOrder: true);
        Description(tools, "open_sample").ShouldContain("STEP 1 of 4");
        Description(tools, "get_ontology").ShouldContain("STEP 2 of 4");
        Description(tools, "find_paths").ShouldContain("STEP 3 of 4");
        Description(tools, "run_query").ShouldContain("STEP 4 of 4");
        var writers = tools.EnumerateArray().Where(tool => !tool.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean()).Select(tool => tool.GetProperty("name").GetString()).ToList();
        writers.ShouldBe(["submit_decision", "complete_step"], ignoreOrder: true);
        tools.EnumerateArray().ShouldAllBe(tool => !tool.GetProperty("annotations").GetProperty("destructiveHint").GetBoolean());
        Description(tools, "get_build_status").ShouldContain("BUILD");
        await Verify(JsonSerializer.Serialize(tools, Indented), extension: "json");
    }

    [Fact]
    public async Task A_sample_question_needs_no_code_and_appears_on_the_watch_page_with_its_repairs()
    {
        using var app = App();
        using var http = app.CreateClient();
        var mcp = await new McpHttp(http).InitializeAsync(Token);

        var opened = (await mcp.CallAsync("open_sample", new { sample = "chinook" }, Token)).Json;
        var context = opened.GetProperty("context").GetString()!;
        var ontology = (await mcp.CallAsync("get_ontology", new { context }, Token)).Json;
        var paths = (await mcp.CallAsync("find_paths", new { context, from = "InvoiceLine", to = TrackAndGenre }, Token)).Json;
        var failed = (await mcp.CallAsync("run_query", new { context, question = RevenueQuestion, sql = "SELECT SUM(Nope) FROM InvoiceLine", concepts = Revenue }, Token)).Json;
        var answered = (await mcp.CallAsync("run_query", new { context, question = RevenueQuestion, sql = RevenueSql, concepts = Revenue }, Token)).Json;
        var watchId = opened.GetProperty("watchUrl").GetString()!.Split("/watch/")[1];
        var watch = await http.GetFromJsonAsync<JsonElement>($"/api/watch/{watchId}", Token);

        opened.GetProperty("title").GetString().ShouldBe("Chinook");
        opened.GetProperty("next").GetString()!.ShouldContain("get_ontology");
        ontology.GetProperty("metrics").EnumerateArray().Select(metric => metric.GetProperty("placeholder").GetString()).ShouldContain("{{metric:revenue}}");
        ontology.GetProperty("relationships").EnumerateArray().First(relationship => relationship.GetProperty("id").GetString() == "Track.hasGenre").GetProperty("join").GetString().ShouldBe("Track.GenreId = Genre.GenreId");
        paths.GetProperty("targets").GetArrayLength().ShouldBe(2);
        failed.GetProperty("ran").GetBoolean().ShouldBeFalse();
        failed.GetProperty("error").GetProperty("code").GetString().ShouldBe("guard.invalid");
        answered.GetProperty("ran").GetBoolean().ShouldBeTrue();
        answered.GetProperty("rows")[0][0].GetDouble().ShouldBe(2328.6);
        answered.GetProperty("expandedSql").GetString()!.ShouldNotContain("{{metric:");
        var answers = watch.GetProperty("answers");
        answers.GetArrayLength().ShouldBe(1);
        answers[0].GetProperty("source").GetString().ShouldBe("agent");
        answers[0].GetProperty("ontology").GetProperty("freshness").GetString().ShouldBe("agent");
        answers[0].GetProperty("ontology").GetProperty("trace").GetProperty("attempts").GetArrayLength().ShouldBe(2);
        answers[0].GetProperty("ontology").GetProperty("trace").GetProperty("outcome").GetString().ShouldBe("answered");
        watch.GetProperty("ontology").GetProperty("classes").GetArrayLength().ShouldBe(10);
    }

    [Fact]
    public async Task Refused_calls_come_back_as_readable_tool_errors()
    {
        using var app = App();
        var mcp = await new McpHttp(app.CreateClient()).InitializeAsync(Token);
        var context = (await mcp.CallAsync("open_sample", new { sample = "chinook" }, Token)).Json.GetProperty("context").GetString()!;

        var delete = (await mcp.CallAsync("run_query", new { context, question = "Remove tracks", sql = "DELETE FROM Track", concepts = Array.Empty<string>() }, Token)).Json;
        var expired = await mcp.CallAsync("get_ontology", new { context = "ctx_unknown" }, Token);
        var tooLong = await mcp.CallAsync("run_query", new { context, question = new string('x', 301), sql = "SELECT 1", concepts = Array.Empty<string>() }, Token);
        var unknownPath = await mcp.CallAsync("find_paths", new { context, from = "Track", to = Unknown }, Token);
        var concept = await mcp.CallAsync("get_values", new { context, element = "Genre" }, Token);
        var frequent = (await mcp.CallAsync("get_values", new { context, element = "Genre.Name" }, Token)).Json;
        var unknownSample = await mcp.CallAsync("open_sample", new { sample = "sakila" }, Token);

        delete.GetProperty("error").GetProperty("code").GetString().ShouldBe("guard.action");
        expired.IsError.ShouldBeTrue();
        expired.Text.ShouldContain("agent.contextExpired");
        tooLong.Text.ShouldContain("agent.tooLong");
        unknownPath.Text.ShouldContain("agent.unknownElement");
        concept.Text.ShouldContain("agent.notValueList");
        frequent.GetProperty("source").GetString().ShouldBe("frequentValues");
        frequent.GetProperty("values").GetArrayLength().ShouldBeGreaterThan(0);
        unknownSample.IsError.ShouldBeTrue();
    }

    [Theory]
    [InlineData("northwind", "SELECT COUNT(*) FROM Orders")]
    [InlineData("aero", "SELECT COUNT(*) FROM FLT_LEG")]
    public async Task Every_sample_opens_without_a_code_and_answers(string sample, string sql)
    {
        using var app = App();
        var mcp = await new McpHttp(app.CreateClient()).InitializeAsync(Token);

        var context = (await mcp.CallAsync("open_sample", new { sample }, Token)).Json.GetProperty("context").GetString()!;
        var result = (await mcp.CallAsync("run_query", new { context, question = "How many rows?", sql, concepts = Array.Empty<string>() }, Token)).Json;

        result.GetProperty("ran").GetBoolean().ShouldBeTrue();
        result.GetProperty("rows")[0][0].GetInt64().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task A_connection_code_opens_the_users_session_shows_queries_live_and_stops_working_when_revoked()
    {
        var logs = new LogCollector();
        using var app = factory.WithWebHostBuilder(builder => builder.UseSetting("KnowledgeGraph:MaxTriples", "1").ConfigureLogging(logging => logging.AddProvider(logs)));
        using var http = app.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        (await http.PostAsync($"/api/sessions/{guided.SessionId}/auto", null, Token)).EnsureSuccessStatusCode();
        using var created = await http.PostAsync($"/api/sessions/{guided.SessionId}/agent/code", null, Token);
        var code = (await created.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("code").GetString()!;
        using var events = await http.GetAsync($"/api/sessions/{guided.SessionId}/agent/events", HttpCompletionOption.ResponseHeadersRead, Token);
        await using var stream = await events.Content.ReadAsStreamAsync(Token);
        var live = SseParser.Create(stream).EnumerateAsync(Token).GetAsyncEnumerator(Token);
        (await live.MoveNextAsync()).ShouldBeTrue();
        live.Current.EventType.ShouldBe("ready");
        var nextEvent = live.MoveNextAsync();
        var mcp = await new McpHttp(http).InitializeAsync(Token);

        var opened = await mcp.CallAsync("open_session", new { connectionCode = code }, Token);
        var context = opened.Json.GetProperty("context").GetString()!;
        var answered = await mcp.CallAsync("run_query", new { context, question = RevenueQuestion, sql = RevenueSql, concepts = Revenue }, Token);
        (await nextEvent.AsTask().WaitAsync(TimeSpan.FromSeconds(30), Token)).ShouldBeTrue();
        var history = (await guided.GetAsync("/questions", Token)).GetProperty("history");
        var status = await http.GetFromJsonAsync<JsonElement>($"/api/sessions/{guided.SessionId}/agent/code", Token);
        (await http.DeleteAsync($"/api/sessions/{guided.SessionId}/agent/code", Token)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var afterRevoke = await mcp.CallAsync("get_ontology", new { context }, Token);
        var reopen = await mcp.CallAsync("open_session", new { connectionCode = code }, Token);

        opened.Json.GetProperty("watchUrl").ValueKind.ShouldBe(JsonValueKind.Null);
        answered.Json.GetProperty("rows")[0][0].GetDouble().ShouldBe(2328.6);
        live.Current.EventType.ShouldBe("answer");
        live.Current.Data.ShouldContain(RevenueQuestion);
        live.Current.Data.ShouldContain("\"freshness\":\"agent\"");
        live.Current.Data.ShouldContain("\"source\":\"agent\"");
        history.EnumerateArray().ShouldContain(answer => answer.GetProperty("source").GetString() == "agent");
        status.GetProperty("active").GetBoolean().ShouldBeTrue();
        afterRevoke.Text.ShouldContain("agent.codeInvalid");
        reopen.Text.ShouldContain("agent.codeInvalid");
        new[] { opened.Text, answered.Text, afterRevoke.Text, reopen.Text }.ShouldAllBe(text => !text.Contains(code, StringComparison.Ordinal) && !text.Contains(guided.SessionId, StringComparison.Ordinal));
        logs.Messages.ShouldAllBe(message => !message.Contains(code, StringComparison.Ordinal));
        logs.Messages.ShouldAllBe(message => !message.Contains(RevenueQuestion, StringComparison.Ordinal) && !message.Contains(context, StringComparison.Ordinal));
        var toolCalls = logs.Messages.Where(message => message.StartsWith("MCP tool ", StringComparison.Ordinal)).ToList();
        var fingerprint = TablesToMeaning.Api.Mcp.AgentTools.Fingerprint(context);
        toolCalls.Select(message => message.Split(' ')[2]).ShouldBe(["open_session", "run_query", "get_ontology", "open_session"]);
        toolCalls.Take(3).ShouldAllBe(message => message.Contains($"context {fingerprint} at ", StringComparison.Ordinal));
        fingerprint.Length.ShouldBe(8);
    }

    [Fact]
    public async Task A_session_needs_steps_one_to_four_and_a_mistyped_code_is_refused()
    {
        using var app = App();
        using var http = app.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        using var created = await http.PostAsync($"/api/sessions/{guided.SessionId}/agent/code", null, Token);
        var code = (await created.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("code").GetString()!;
        var mcp = await new McpHttp(http).InitializeAsync(Token);

        var early = await mcp.CallAsync("open_session", new { connectionCode = code }, Token);
        var wrong = await mcp.CallAsync("open_session", new { connectionCode = "not-a-code" }, Token);

        early.Text.ShouldContain("agent.stepsIncomplete");
        wrong.Text.ShouldContain("agent.codeInvalid");
    }

    [Fact]
    public async Task An_assistant_can_connect_once_step_three_is_completed_before_any_metric()
    {
        using var app = App();
        using var http = app.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        var walkthrough = GuidedClient.WalkthroughAnswers("chinook");
        for (var step = 0; step < 3; step++)
        {
            await guided.AnswerStepAsync(step, walkthrough, null, Token);
        }

        using var created = await http.PostAsync($"/api/sessions/{guided.SessionId}/agent/code", null, Token);
        var code = (await created.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("code").GetString()!;
        var mcp = await new McpHttp(http).InitializeAsync(Token);
        var opened = await mcp.CallAsync("open_session", new { connectionCode = code }, Token);
        var context = opened.Json.GetProperty("context").GetString()!;
        var ontology = (await mcp.CallAsync("get_ontology", new { context }, Token)).Json;
        var count = (await mcp.CallAsync("run_query", new { context, question = "How many tracks?", sql = "SELECT COUNT(*) FROM Track", concepts = TrackOnly }, Token)).Json;

        opened.IsError.ShouldBeFalse(opened.Text);
        ontology.GetProperty("metrics").GetArrayLength().ShouldBe(0);
        count.GetProperty("rows")[0][0].GetInt64().ShouldBe(3503);
    }

    [Fact]
    public async Task Two_MCP_sessions_from_the_same_address_do_not_use_up_each_others_quota()
    {
        using var app = App(("Mcp:QueriesPerSessionPerMinute", "2"), ("Mcp:QueriesPerContextPerMinute", "100"));
        var first = await new McpHttp(app.CreateClient()).InitializeAsync(Token);
        var second = await new McpHttp(app.CreateClient()).InitializeAsync(Token);
        var firstContext = (await first.CallAsync("open_sample", new { sample = "chinook" }, Token)).Json.GetProperty("context").GetString()!;
        var secondContext = (await second.CallAsync("open_sample", new { sample = "chinook" }, Token)).Json.GetProperty("context").GetString()!;
        var query = new { question = "How many tracks?", sql = "SELECT COUNT(*) FROM Track", concepts = new[] { "Track" } };

        var firstRuns = new List<ToolResult>();
        for (var run = 0; run < 3; run++)
        {
            firstRuns.Add(await first.CallAsync("run_query", new { context = firstContext, query.question, query.sql, query.concepts }, Token));
        }

        var secondRun = await second.CallAsync("run_query", new { context = secondContext, query.question, query.sql, query.concepts }, Token);

        first.SessionId.ShouldNotBeNull();
        second.SessionId.ShouldNotBe(first.SessionId);
        firstRuns.Take(2).ShouldAllBe(result => !result.IsError);
        firstRuns[2].IsError.ShouldBeTrue();
        firstRuns[2].Text.ShouldContain("agent.rate");
        secondRun.IsError.ShouldBeFalse();
        secondRun.Json.GetProperty("ran").GetBoolean().ShouldBeTrue();
    }

    [Theory]
    [InlineData(null, HttpStatusCode.OK)]
    [InlineData("https://claude.ai", HttpStatusCode.OK)]
    [InlineData("https://evil.example", HttpStatusCode.Forbidden)]
    public async Task An_Origin_header_must_be_allowed_and_no_Origin_is_accepted(string? origin, HttpStatusCode expected)
    {
        using var app = App();
        var mcp = new McpHttp(app.CreateClient(), origin);

        var (status, _) = await mcp.PostAsync(new { jsonrpc = "2.0", id = 0, method = "initialize", @params = new { protocolVersion = McpHttp.Protocol, capabilities = new { }, clientInfo = new { name = "tests", version = "1" } } }, Token);

        status.ShouldBe(expected);
    }

    [Fact]
    public async Task The_endpoint_and_codes_can_be_turned_off()
    {
        using var app = App(("Mcp:Enabled", "false"));
        using var http = app.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);

        var (status, body) = await new McpHttp(http).PostAsync(new { jsonrpc = "2.0", id = 0, method = "initialize", @params = new { protocolVersion = McpHttp.Protocol, capabilities = new { }, clientInfo = new { name = "tests", version = "1" } } }, Token);
        using var code = await http.PostAsync($"/api/sessions/{guided.SessionId}/agent/code", null, Token);

        status.ShouldNotBe(HttpStatusCode.OK);
        body?.TryGetProperty("result", out _).ShouldNotBe(true);
        code.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_official_client_lists_the_tools_and_opens_a_sample()
    {
        using var app = App();
        using var http = app.CreateClient();
        var transport = new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri(http.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp }, http, NullLoggerFactory.Instance, ownsHttpClient: false);
        await using var client = await McpClient.CreateAsync(transport, cancellationToken: Token);

        var tools = await client.ListToolsAsync(cancellationToken: Token);
        var opened = await client.CallToolAsync("open_sample", new Dictionary<string, object?>(StringComparer.Ordinal) { ["sample"] = "aero" }, cancellationToken: Token);

        tools.Count.ShouldBe(11);
        (opened.IsError ?? false).ShouldBeFalse();
    }

    [Fact]
    public async Task An_unknown_watch_page_is_not_found()
    {
        using var app = App();
        using var http = app.CreateClient();

        using var page = await http.GetAsync("/api/watch/nope", Token);
        using var events = await http.GetAsync("/api/watch/nope/events", Token);

        page.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        events.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("claude-ai", null, "claude-ai")]
    [InlineData(null, "Claude-User", "claude-ai")]
    [InlineData("claude-code", "node", "claude-code")]
    [InlineData("Visual Studio Code", null, "vscode")]
    [InlineData("cursor-vscode", null, "cursor")]
    [InlineData("tests", "python-httpx/0.28.1", "other")]
    public void The_client_family_comes_from_its_name_or_user_agent(string? name, string? userAgent, string expected) =>
        TablesToMeaning.Api.Mcp.AgentTools.ClientFamily(name, userAgent).ShouldBe(expected);

    [Fact]
    public async Task Usage_counts_are_anonymous_and_need_the_operators_token()
    {
        using var closed = App();
        using var closedHttp = closed.CreateClient();
        (await closedHttp.GetAsync("/api/usage", Token)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var usagePath = Path.Combine(factory.SessionsRoot, $"usage-{Guid.NewGuid():N}.json");
        using var app = App(("Usage:Token", "operator-secret"), ("Usage:Path", usagePath));
        using var http = app.CreateClient();
        await GuidedClient.StartAsync(http, "aero", Token);
        var mcp = await new McpHttp(http).InitializeAsync(Token);
        var context = (await mcp.CallAsync("open_sample", new { sample = "chinook" }, Token)).Json.GetProperty("context").GetString()!;
        await mcp.CallAsync("run_query", new { context, question = "How many tracks?", sql = "SELECT COUNT(*) FROM Track", concepts = Array.Empty<string>() }, Token);
        await mcp.CallAsync("run_query", new { context, question = "Remove", sql = "DELETE FROM Track", concepts = Array.Empty<string>() }, Token);
        using var wrong = new HttpRequestMessage(HttpMethod.Get, "/api/usage");
        wrong.Headers.Add("X-Usage-Token", "guess");
        using var right = new HttpRequestMessage(HttpMethod.Get, "/api/usage");
        right.Headers.Add("X-Usage-Token", "operator-secret");

        var refused = await http.SendAsync(wrong, Token);
        var usage = await (await http.SendAsync(right, Token)).Content.ReadFromJsonAsync<JsonElement>(Token);

        refused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var today = usage.GetProperty("days").EnumerateArray().Last().GetProperty("counts");
        today.GetProperty("app.sessions.sample.aero").GetInt64().ShouldBeGreaterThanOrEqualTo(1);
        today.GetProperty("mcp.contexts.sample.chinook").GetInt64().ShouldBeGreaterThanOrEqualTo(1);
        today.GetProperty("mcp.clients.other").GetInt64().ShouldBeGreaterThanOrEqualTo(1);
        today.GetProperty("mcp.queries.ran").GetInt64().ShouldBeGreaterThanOrEqualTo(1);
        today.GetProperty("mcp.queries.failed").GetInt64().ShouldBeGreaterThanOrEqualTo(1);
        today.TryGetProperty("app.sessions.sample.chinook", out _).ShouldBeFalse("the hidden sample session of open_sample is not usage");
        usage.GetRawText().ShouldNotContain(context);
    }

    private static string Description(JsonElement tools, string name) =>
        tools.EnumerateArray().First(tool => tool.GetProperty("name").GetString() == name).GetProperty("description").GetString()!;

    private sealed class LogCollector : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public IReadOnlyCollection<string> Messages => _messages;

        public ILogger CreateLogger(string categoryName) => new Collector(_messages);

        public void Dispose()
        {
        }

        private sealed class Collector(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                messages.Enqueue(formatter(state, exception) + exception);
        }
    }
}
