using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Api.IntegrationTests;

/// <summary>Security headers, rate limits, forwarded headers that a client cannot spoof, and logs without secrets.</summary>
public sealed class SecurityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    /// <summary>The Cytoscape version the CSP's style hash was computed for (web/package.json pins it exactly).</summary>
    private const string CytoscapeVersion = "3.35.0";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_response_carries_the_security_headers_and_a_strict_policy()
    {
        using var http = factory.CreateClient();

        using var page = await http.GetAsync(new Uri("/", UriKind.Relative), Token);
        using var api = await http.GetAsync(new Uri("/api/samples", UriKind.Relative), Token);

        foreach (var response in new[] { page, api })
        {
            response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
            response.Headers.GetValues("X-Frame-Options").ShouldBe(["DENY"]);
            response.Headers.GetValues("Referrer-Policy").ShouldBe(["no-referrer"]);
            var policy = response.Headers.GetValues("Content-Security-Policy").Single();
            policy.ShouldContain("script-src 'self';");
            policy.ShouldContain("frame-ancestors 'none'");
            policy.ShouldNotContain("unsafe-inline");
        }
    }

    [Fact]
    public async Task The_only_inline_style_allowed_is_the_stylesheet_of_the_pinned_cytoscape()
    {
        using var http = factory.CreateClient();
        using var response = await http.GetAsync(new Uri("/api/samples", UriKind.Relative), Token);
        var hash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(".__________cytoscape_container { position: relative; }")));
        var package = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(RepositoryPaths.Root, "web", "package.json"), Token));

        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain($"'sha256-{hash}'");
        package.RootElement.GetProperty("dependencies").GetProperty("cytoscape").GetString().ShouldBe(CytoscapeVersion, "a Cytoscape upgrade may change its stylesheet: check the CSP hash in Security.cs");
    }

    [Fact]
    public async Task Too_many_sessions_from_one_client_are_refused_for_a_minute()
    {
        using var app = factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimits:SessionsPerMinute", "2"));
        using var http = app.CreateClient();

        var statuses = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var response = await http.PostAsJsonAsync(new Uri("/api/sessions", UriKind.Relative), new { sampleId = "chinook" }, Token);
            statuses.Add(response.StatusCode);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                response.Headers.RetryAfter!.Delta.ShouldBe(TimeSpan.FromMinutes(1));
                (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("code").GetString().ShouldBe("limit.rate");
            }
        }

        statuses.ShouldBe([HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.TooManyRequests]);
    }

    [Fact]
    public async Task Behind_a_trusted_proxy_the_client_address_is_the_one_the_proxy_appended()
    {
        var llm = new ScriptedLlm(call => call.IsLinking ? ScriptedLlm.Links(("revenue", "metric.revenue")) : ScriptedLlm.Sql("SELECT {{metric:revenue}} FROM InvoiceLine"));
        using var app = factory.WithWebHostBuilder(builder => builder
            .UseSetting("ForwardedHeaders:TrustAllProxies", "true")
            .UseSetting("QueryQuota:Enabled", "true")
            .UseSetting("QueryQuota:PerIpPerDay", "1")
            .ConfigureTestServices(services => services.AddSingleton<ILlmClientFactory>(new ScriptedLlmFactory(llm, configured: true))));
        using var http = app.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        using (var auto = await http.PostAsync(new Uri($"/api/sessions/{guided.SessionId}/auto", UriKind.Relative), null, Token))
        {
            auto.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var first = await AskAsync(http, guided.SessionId, "1.1.1.1, 10.0.0.7");
        var spoofed = await AskAsync(http, guided.SessionId, "2.2.2.2, 10.0.0.7");
        var other = await AskAsync(http, guided.SessionId, "10.0.0.8");

        first.ShouldBe(HttpStatusCode.OK);
        spoofed.ShouldBe(HttpStatusCode.TooManyRequests, "a different first address is the client's own claim; the proxy's address decides");
        other.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Behind_a_proxy_that_sets_its_own_header_only_that_header_counts()
    {
        using var app = factory.WithWebHostBuilder(builder => builder
            .UseSetting("ForwardedHeaders:TrustAllProxies", "true")
            .UseSetting("ForwardedHeaders:ForHeaderName", "X-Real-IP")
            .UseSetting("RateLimits:SessionsPerMinute", "1"));
        using var http = app.CreateClient();

        var first = await CreateSessionAsync(http, ("X-Real-IP", "1.1.1.1"), ("X-Forwarded-For", "3.3.3.3"));
        var spoofed = await CreateSessionAsync(http, ("X-Real-IP", "1.1.1.1"), ("X-Forwarded-For", "4.4.4.4"));
        var other = await CreateSessionAsync(http, ("X-Real-IP", "5.5.5.5"));

        first.ShouldBe(HttpStatusCode.Accepted);
        spoofed.ShouldBe(HttpStatusCode.TooManyRequests, "X-Forwarded-For is the client's own claim here");
        other.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task Logs_never_contain_a_key_the_user_brings()
    {
        const string Key = "sk-ant-never-in-logs-4242";
        var sink = new LogSink();
        var llm = new ScriptedLlm(call => call.IsLinking ? ScriptedLlm.Links(("revenue", "metric.revenue")) : ScriptedLlm.Sql("SELECT {{metric:revenue}} FROM InvoiceLine"));
        using var app = factory.WithWebHostBuilder(builder => builder
            .ConfigureTestServices(services => services
                .AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(sink))
                .AddSingleton<ILlmClientFactory>(new ScriptedLlmFactory(llm, configured: false))));
        using var http = app.CreateClient();
        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        using (var auto = await http.PostAsync(new Uri($"/api/sessions/{guided.SessionId}/auto", UriKind.Relative), null, Token))
        {
            auto.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/sessions/{guided.SessionId}/query", UriKind.Relative)) { Content = JsonContent.Create(new { question = "What is the total revenue?" }) };
        request.Headers.Add("X-Llm-Api-Key", Key);
        using var answered = await http.SendAsync(request, Token);

        answered.StatusCode.ShouldBe(HttpStatusCode.OK);
        sink.Messages.ShouldNotBeEmpty();
        sink.Messages.ShouldAllBe(message => !message.Contains(Key, StringComparison.Ordinal));
    }

    private static async Task<HttpStatusCode> AskAsync(HttpClient http, string sessionId, string forwardedFor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/sessions/{sessionId}/query", UriKind.Relative)) { Content = JsonContent.Create(new { question = "What is the total revenue?" }) };
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        using var response = await http.SendAsync(request, Token);
        return response.StatusCode;
    }

    private static async Task<HttpStatusCode> CreateSessionAsync(HttpClient http, params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/sessions", UriKind.Relative)) { Content = JsonContent.Create(new { sampleId = "chinook" }) };
        foreach (var (name, value) in headers)
        {
            request.Headers.Add(name, value);
        }

        using var response = await http.SendAsync(request, Token);
        return response.StatusCode;
    }

    private sealed class LogSink : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public IReadOnlyCollection<string> Messages => _messages;

        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class Logger(LogSink sink, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                sink._messages.Enqueue($"{category}: {formatter(state, exception)} {exception}");
        }
    }
}
