using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Api.IntegrationTests;

/// <summary>The Build path: uploading a SQLite file, its checks and the truncation notice.</summary>
public sealed class UploadEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_upload_starts_a_session_without_a_sample()
    {
        using var http = factory.CreateClient();

        using var response = await UploadAsync(http, await File.ReadAllBytesAsync(RepositoryPaths.SampleDatabase("aero"), Token));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        var sessionId = body.GetProperty("sessionId").GetString()!;
        var guided = await GuidedClient.WaitAsync(http, sessionId, Token);
        var overview = await guided.GetAsync(string.Empty, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        body.GetProperty("willTruncate").GetBoolean().ShouldBeFalse();
        body.GetProperty("tripleLimit").GetInt64().ShouldBe(200_000);
        body.GetProperty("estimatedTriples").GetInt64().ShouldBeGreaterThan(9487);
        overview.GetProperty("sampleId").ValueKind.ShouldBe(JsonValueKind.Null);
        overview.GetProperty("hasWalkthrough").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Says_at_upload_time_when_the_knowledge_graph_will_be_truncated()
    {
        using var app = factory.WithWebHostBuilder(builder => builder.UseSetting("KnowledgeGraph:MaxTriples", "1000"));
        using var http = app.CreateClient();

        using var response = await UploadAsync(http, await File.ReadAllBytesAsync(RepositoryPaths.SampleDatabase("aero"), Token));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        body.GetProperty("willTruncate").GetBoolean().ShouldBeTrue();
        body.GetProperty("tripleLimit").GetInt64().ShouldBe(1000);
    }

    private static readonly string[] NonSessionFolders = ["usage", "agent-codes"];

    [Fact]
    public async Task Rejects_files_that_are_not_databases_and_requests_without_a_file()
    {
        using var http = factory.CreateClient();

        using var text = await UploadAsync(http, "just some text"u8.ToArray());
        using var json = await http.PostAsJsonAsync(new Uri("/api/sessions/upload", UriKind.Relative), new { file = "x" }, Token);
        using var empty = await http.PostAsync(new Uri("/api/sessions/upload", UriKind.Relative), new MultipartFormDataContent(), Token);

        text.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await text.Content.ReadFromJsonAsync<JsonElement>(Token);
        problem.GetProperty("title").GetString().ShouldBe("The file is not a SQLite database.");
        problem.GetProperty("code").GetString().ShouldBe("upload.notSqlite", "the UI words the error from its resources");
        json.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        empty.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        // Usage counts and connection codes have their own folders next to the sessions; every other folder is a session.
        Directory.EnumerateDirectories(factory.SessionsRoot)
            .Where(folder => !NonSessionFolders.Contains(Path.GetFileName(folder)))
            .ShouldAllBe(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any(file => file.EndsWith("session.json", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Rejects_files_over_the_size_limit()
    {
        using var app = factory.WithWebHostBuilder(builder => builder.UseSetting("Ingest:MaxFileBytes", "4096"));
        using var http = app.CreateClient();

        using var response = await UploadAsync(http, await File.ReadAllBytesAsync(RepositoryPaths.SampleDatabase("chinook"), Token));

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        problem.GetProperty("code").GetString().ShouldBe("upload.tooLarge");
        problem.GetProperty("parameters").GetProperty("limitMb").GetString().ShouldBe("0");
    }

    [Fact]
    public async Task An_unknown_or_expired_session_answers_with_its_code()
    {
        using var http = factory.CreateClient();

        using var response = await http.GetAsync(new Uri("/api/sessions/AAAAAAAAAAAAAAAAAAAAAA", UriKind.Relative), Token);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        problem.GetProperty("code").GetString().ShouldBe("session.expired");
        problem.GetProperty("title").GetString().ShouldBe("Session not found or expired.");
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient http, byte[] content)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.sqlite3");
        form.Add(file, "file", "upload.sqlite");
        return await http.PostAsync(new Uri("/api/sessions/upload", UriKind.Relative), form, Token);
    }
}
