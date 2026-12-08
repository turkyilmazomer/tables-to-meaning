using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TablesToMeaning.Api.IntegrationTests;

/// <summary>A secondary host name (such as the address a host generated) sends page visits to the main address.</summary>
public sealed class HostRedirectTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string OldHost = "old-address.example.net";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private HttpClient Client(string host) =>
        factory.WithWebHostBuilder(builder => builder
                .UseSetting("HostRedirect:TargetUrl", "https://ontology.example.org")
                .UseSetting("HostRedirect:FromHosts:0", OldHost))
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri($"http://{host}") });

    [Fact]
    public async Task Page_visits_to_the_old_host_move_permanently_with_path_and_query()
    {
        using var http = Client(OldHost);

        using var page = await http.GetAsync(new Uri("/app?sample=chinook", UriKind.Relative), Token);
        page.StatusCode.ShouldBe(HttpStatusCode.MovedPermanently);
        page.Headers.Location.ShouldBe(new Uri("https://ontology.example.org/app?sample=chinook"));

        using var head = new HttpRequestMessage(HttpMethod.Head, new Uri("/", UriKind.Relative));
        using var headResponse = await http.SendAsync(head, Token);
        headResponse.StatusCode.ShouldBe(HttpStatusCode.MovedPermanently);
        headResponse.Headers.Location.ShouldBe(new Uri("https://ontology.example.org/"));
    }

    [Fact]
    public async Task Writes_the_MCP_endpoint_and_health_checks_stay_on_the_old_host()
    {
        using var http = Client(OldHost);

        using var health = await http.GetAsync(new Uri("/health", UriKind.Relative), Token);
        health.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var mcp = await http.GetAsync(new Uri("/mcp", UriKind.Relative), Token);
        mcp.StatusCode.ShouldNotBe(HttpStatusCode.MovedPermanently);

        using var create = await http.PostAsJsonAsync(new Uri("/api/sessions", UriKind.Relative), new { sampleId = "nope" }, Token);
        create.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Other_hosts_are_served_as_before()
    {
        using var http = Client("ontology.example.org");

        using var page = await http.GetAsync(new Uri("/", UriKind.Relative), Token);
        page.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await page.Content.ReadAsStringAsync(Token)).ShouldContain(ApiFactory.IndexMarker);
    }
}
