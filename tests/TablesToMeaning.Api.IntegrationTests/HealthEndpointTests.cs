using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace TablesToMeaning.Api.IntegrationTests;

public sealed class HealthEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string SecretCheckName = "secret-dependency-check";
    private const string SecretDescription = "connection string Server=db.internal;Password=hunter2";
    private const string SecretExceptionMessage = "timeout talking to db.internal";
    private const string SecretVersion = "9.9.9-internal";

    [Theory]
    [InlineData("/health")]
    [InlineData("/alive")]
    public async Task Health_endpoints_report_healthy_as_plain_status_text(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/plain");
        body.ShouldBe("Healthy");
    }

    [Fact]
    public async Task Health_reports_only_the_status_when_a_dependency_fails()
    {
        await using var unhealthyFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services
                .AddHealthChecks()
                .AddCheck(SecretCheckName, () => HealthCheckResult.Unhealthy(
                    SecretDescription,
                    new InvalidOperationException(SecretExceptionMessage),
                    new Dictionary<string, object> { ["version"] = SecretVersion }))));
        using var client = unhealthyFactory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        body.ShouldBe("Unhealthy");
        body.ShouldNotContain(SecretCheckName);
        body.ShouldNotContain(SecretDescription);
        body.ShouldNotContain(SecretExceptionMessage);
        body.ShouldNotContain(SecretVersion);
    }
}
