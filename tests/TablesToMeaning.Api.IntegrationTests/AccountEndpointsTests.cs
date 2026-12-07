using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TablesToMeaning.Application.Accounts;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Api.IntegrationTests;

/// <summary>Accounts over HTTP: sign-in links, the cookie, saved ontologies, ownership, deletion and limits.</summary>
public sealed class AccountEndpointsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private (WebApplicationFactory<Program> App, Mailbox Mail) App(params (string Key, string Value)[] settings)
    {
        var mail = new Mailbox();
        var app = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("KnowledgeGraph:MaxTriples", "1");
            builder.UseSetting("App:PublicUrl", "https://ontology.example");
            builder.UseSetting("Admin:NotifyEmail", "operator@example.com");
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(services => services.AddSingleton<IEmailSender>(mail));
        });
        return (app, mail);
    }

    [Fact]
    public async Task Sign_up_upload_and_keep_an_ontology_that_only_its_owner_can_open_then_delete_everything()
    {
        var (app, mail) = App();
        using var _ = app;
        using var ada = app.CreateClient();
        using var stranger = app.CreateClient();

        var before = await ada.GetFromJsonAsync<JsonElement>("/api/account", Token);
        await SignInAsync(ada, mail, "ada@example.com");
        var me = await ada.GetFromJsonAsync<JsonElement>("/api/account", Token);
        var upload = await (await UploadAsync(ada, "shop.sqlite")).Content.ReadFromJsonAsync<JsonElement>(Token);
        var sessionId = upload.GetProperty("sessionId").GetString()!;
        await GuidedClient.WaitAsync(ada, sessionId, Token);
        var list = await ada.GetFromJsonAsync<JsonElement>("/api/account/ontologies", Token);
        using var mine = await ada.GetAsync($"/api/sessions/{sessionId}/schema", Token);
        using var theirs = await stranger.GetAsync($"/api/sessions/{sessionId}/schema", Token);
        using var theirCode = await stranger.PostAsync($"/api/sessions/{sessionId}/agent/code", null, Token);

        before.GetProperty("authenticated").GetBoolean().ShouldBeFalse();
        me.GetProperty("email").GetString().ShouldBe("ada@example.com");
        me.GetProperty("maxOntologies").GetInt32().ShouldBe(3);
        upload.GetProperty("saved").GetBoolean().ShouldBeTrue(upload.GetRawText());
        list.GetProperty("ontologies")[0].GetProperty("name").GetString().ShouldBe("shop.sqlite");
        list.GetProperty("ontologies")[0].GetProperty("tables").GetInt32().ShouldBeGreaterThan(0);
        mine.StatusCode.ShouldBe(HttpStatusCode.OK);
        theirs.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        theirCode.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        mail.Sent.ShouldContain(message => message.To == "operator@example.com" && message.Text.Contains("ada@example.com", StringComparison.Ordinal));

        (await ada.DeleteAsync("/api/account", Token)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var after = await ada.GetFromJsonAsync<JsonElement>("/api/account", Token);
        using var gone = await stranger.GetAsync($"/api/sessions/{sessionId}/schema", Token);

        after.GetProperty("authenticated").GetBoolean().ShouldBeFalse();
        gone.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        Directory.Exists(Path.Combine(factory.SessionsRoot, sessionId)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_trial_upload_can_be_kept_after_signing_in_up_to_the_limit_and_deleted()
    {
        var (app, mail) = App(("Accounts:MaxOntologies", "1"));
        using var _ = app;
        using var http = app.CreateClient();
        var first = (await (await UploadAsync(http, "a.sqlite")).Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("sessionId").GetString()!;
        var second = (await (await UploadAsync(http, "b.sqlite")).Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("sessionId").GetString()!;

        using var anonymous = await http.PostAsJsonAsync("/api/account/ontologies", new { sessionId = first, name = "a.sqlite" }, Token);
        await SignInAsync(http, mail, "bob@example.com");
        using var kept = await http.PostAsJsonAsync("/api/account/ontologies", new { sessionId = first, name = "a.sqlite" }, Token);
        using var over = await http.PostAsJsonAsync("/api/account/ontologies", new { sessionId = second, name = "b.sqlite" }, Token);
        using var unknown = await http.PostAsJsonAsync("/api/account/ontologies", new { sessionId = "nope", name = "x" }, Token);
        var overProblem = await over.Content.ReadFromJsonAsync<JsonElement>(Token);
        using var deleted = await http.DeleteAsync($"/api/account/ontologies/{first}", Token);
        using var deletedAgain = await http.DeleteAsync($"/api/account/ontologies/{first}", Token);

        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        kept.StatusCode.ShouldBe(HttpStatusCode.OK);
        over.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        overProblem.GetProperty("code").GetString().ShouldBe("account.quota");
        overProblem.GetProperty("parameters").GetProperty("max").GetString().ShouldBe("1");
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        deletedAgain.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Link_requests_do_not_reveal_who_has_an_account_and_bad_links_are_refused()
    {
        var (app, mail) = App();
        using var _ = app;
        using var http = app.CreateClient();
        await SignInAsync(http, mail, "cem@example.com");

        using var known = await http.PostAsJsonAsync("/api/auth/link", new { email = "cem@example.com", locale = "en" }, Token);
        using var unknown = await http.PostAsJsonAsync("/api/auth/link", new { email = "new@example.com", locale = "en" }, Token);
        using var invalid = await http.PostAsJsonAsync("/api/auth/link", new { email = "not-an-address" }, Token);
        using var bad = await http.PostAsJsonAsync("/api/auth/verify", new { token = "made-up" }, Token);
        using var logout = await http.PostAsync("/api/auth/logout", null, Token);
        var afterLogout = await http.GetFromJsonAsync<JsonElement>("/api/account", Token);
        using var listAfterLogout = await http.GetAsync("/api/account/ontologies", Token);

        known.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        unknown.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await known.Content.ReadAsStringAsync(Token)).ShouldBe(await unknown.Content.ReadAsStringAsync(Token));
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        bad.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await bad.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("code").GetString().ShouldBe("account.linkInvalid");
        logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        afterLogout.GetProperty("authenticated").GetBoolean().ShouldBeFalse();
        listAfterLogout.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Sign_in_requests_are_rate_limited_and_the_cookie_is_http_only()
    {
        var (app, mail) = App(("RateLimits:AuthPerMinute", "2"));
        using var _ = app;
        using var http = app.CreateClient();

        using var first = await http.PostAsJsonAsync("/api/auth/link", new { email = "dan@example.com" }, Token);
        using var verify = await http.PostAsJsonAsync("/api/auth/verify", new { token = TokenOf(mail.Sent[^1]) }, Token);
        using var third = await http.PostAsJsonAsync("/api/auth/link", new { email = "dan@example.com" }, Token);

        first.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        verify.StatusCode.ShouldBe(HttpStatusCode.OK);
        var cookie = verify.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("ttm.auth=", StringComparison.Ordinal));
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("samesite=lax", Case.Insensitive);
        third.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task The_example_shows_a_samples_ontology_and_prepared_answers_without_a_session()
    {
        var (app, _) = App();
        using var __ = app;
        using var http = app.CreateClient();

        var example = await http.GetFromJsonAsync<JsonElement>("/api/example/chinook", Token);
        using var unknown = await http.GetAsync("/api/example/sakila", Token);

        example.GetProperty("title").GetString().ShouldBe("Chinook");
        example.GetProperty("ontology").GetProperty("classes").GetArrayLength().ShouldBe(10);
        example.GetProperty("answers").GetArrayLength().ShouldBeInRange(1, 4);
        example.GetProperty("answers")[0].GetProperty("ontology").GetProperty("trace").GetProperty("result").GetProperty("rows").GetArrayLength().ShouldBeGreaterThan(0);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static string TokenOf(EmailMessage message) => message.Text.Split("#token=")[1].Split('\n')[0].Trim();

    private static async Task SignInAsync(HttpClient http, Mailbox mail, string email)
    {
        using var link = await http.PostAsJsonAsync("/api/auth/link", new { email, locale = "en" }, Token);
        link.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var message = mail.Sent.Last(sent => sent.To == email);
        message.Text.ShouldStartWith("Open this link");
        using var verify = await http.PostAsJsonAsync("/api/auth/verify", new { token = TokenOf(message) }, Token);
        verify.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient http, string name)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(await File.ReadAllBytesAsync(RepositoryPaths.SampleDatabase("chinook"), Token));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.sqlite3");
        form.Add(file, "file", name);
        var response = await http.PostAsync(new Uri("/api/sessions/upload", UriKind.Relative), form, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        return response;
    }

    private sealed class Mailbox : IEmailSender
    {
        private readonly ConcurrentQueue<EmailMessage> _sent = new();

        public IReadOnlyList<EmailMessage> Sent => [.. _sent];

        public Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            _sent.Enqueue(message);
            return Task.FromResult(true);
        }
    }
}
