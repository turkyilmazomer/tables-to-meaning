using System.Net.Http.Json;

namespace TablesToMeaning.Api.IntegrationTests;

public sealed class SampleEndpointsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Lists_the_bundled_samples()
    {
        using var client = factory.CreateClient();

        var samples = await client.GetFromJsonAsync<List<SampleResponse>>(new Uri("/api/samples", UriKind.Relative), TestContext.Current.CancellationToken);

        samples.ShouldNotBeNull().Select(sample => sample.Id).ShouldBe(["aero", "chinook", "northwind"]);
        samples.ShouldAllBe(sample => sample.License.Length > 0 && sample.Attribution.Length > 0);
        samples.Where(sample => sample.Synthetic).Select(sample => sample.Id).ShouldBe(["aero"]);
        samples.Where(sample => !sample.Synthetic).ShouldAllBe(sample => sample.License == "MIT");
    }

    private sealed record SampleResponse(string Id, string Title, string Description, string License, string Attribution, bool Synthetic);
}
