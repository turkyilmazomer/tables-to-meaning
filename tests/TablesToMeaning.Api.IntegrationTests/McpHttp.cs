using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace TablesToMeaning.Api.IntegrationTests;

/// <summary>The result of a tool call: the parsed JSON, or the error text when the call was refused.</summary>
/// <param name="IsError">The tool reported an error.</param>
/// <param name="Text">The text content.</param>
internal sealed record ToolResult(bool IsError, string Text)
{
    public JsonElement Json => JsonDocument.Parse(Text).RootElement;
}

/// <summary>
/// A raw MCP Streamable HTTP client for tests: every header is under the test's control (MCP session, Origin,
/// protocol revision), and responses in JSON or SSE form are read the same way.
/// </summary>
internal sealed class McpHttp(HttpClient http, string? origin = null)
{
    public const string Protocol = "2025-11-25";

    private int _nextId;

    public string? SessionId { get; private set; }

    public async Task<(HttpStatusCode Status, JsonElement? Body)> PostAsync(object body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        request.Headers.Add("MCP-Protocol-Version", Protocol);
        if (SessionId is not null)
        {
            request.Headers.Add("Mcp-Session-Id", SessionId);
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        using var response = await http.SendAsync(request, cancellationToken);
        if (response.Headers.TryGetValues("Mcp-Session-Id", out var sessions))
        {
            SessionId = sessions.First();
        }

        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        var data = text.Split('\n').Where(line => line.StartsWith("data: ", StringComparison.Ordinal)).Select(line => line[6..]).LastOrDefault();
        var json = data ?? (text.TrimStart().StartsWith('{') ? text : null);
        return (response.StatusCode, json is null ? null : JsonDocument.Parse(json).RootElement.Clone());
    }

    public async Task<McpHttp> InitializeAsync(CancellationToken cancellationToken)
    {
        var (status, _) = await PostAsync(new { jsonrpc = "2.0", id = 0, method = "initialize", @params = new { protocolVersion = Protocol, capabilities = new { }, clientInfo = new { name = "tests", version = "1" } } }, cancellationToken);
        status.ShouldBe(HttpStatusCode.OK);
        await PostAsync(new { jsonrpc = "2.0", method = "notifications/initialized" }, cancellationToken);
        return this;
    }

    public async Task<JsonElement> ListToolsAsync(CancellationToken cancellationToken)
    {
        var (_, body) = await PostAsync(new { jsonrpc = "2.0", id = ++_nextId, method = "tools/list" }, cancellationToken);
        return body!.Value.GetProperty("result").GetProperty("tools");
    }

    public async Task<ToolResult> CallAsync(string name, object arguments, CancellationToken cancellationToken)
    {
        var (status, body) = await PostAsync(new { jsonrpc = "2.0", id = ++_nextId, method = "tools/call", @params = new { name, arguments } }, cancellationToken);
        status.ShouldBe(HttpStatusCode.OK);
        var root = body!.Value;
        if (root.TryGetProperty("error", out var error))
        {
            return new ToolResult(true, error.GetProperty("message").GetString()!);
        }

        var result = root.GetProperty("result");
        var isError = result.TryGetProperty("isError", out var flag) && flag.GetBoolean();
        return new ToolResult(isError, result.GetProperty("content")[0].GetProperty("text").GetString()!);
    }
}
