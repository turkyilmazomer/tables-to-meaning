using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TablesToMeaning.Application.Ports;

namespace TablesToMeaning.Api.IntegrationTests;

/// <summary>
/// Runs on its own: the start-up warm-up builds a real knowledge graph, which under coverage and next to the other
/// classes' builds can take minutes of CPU it does not get.
/// </summary>
[CollectionDefinition(nameof(KnowledgeGraphCacheRunsAlone), DisableParallelization = true)]
public sealed class KnowledgeGraphCacheRunsAlone;

/// <summary>The knowledge graph cache: warmed at start-up, restored for a session with the same decisions.</summary>
[Collection(nameof(KnowledgeGraphCacheRunsAlone))]
public sealed class KnowledgeGraphCacheTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    /// <summary>
    /// Longer than the warm-up may legitimately take: it waits up to 3 minutes for the pipeline and 3 more for the
    /// knowledge graph (<c>HiddenSampleSession.MaxWait</c>). On a slow CI runner under coverage it once finished after a
    /// 5-minute patience had run out, and the test failed although the warm-up succeeded.
    /// </summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(8);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Auto_mode_on_a_warmed_sample_restores_the_graph_instead_of_building_it()
    {
        using var app = factory.WithWebHostBuilder(builder => builder
            .UseSetting("KnowledgeGraph:WarmCache", "true")
            .UseSetting("KnowledgeGraph:WarmSamples", "chinook"));
        using var http = app.CreateClient();
        var cacheFolder = Path.Combine(factory.SessionsRoot, ".kg-cache");
        // Warmed: one cache entry (Auto mode, which in Explore applies the walkthrough), and the hidden warm-up session is deleted again.
        await WaitAsync(() => Task.FromResult(
            Directory.Exists(cacheFolder)
            && Directory.EnumerateDirectories(cacheFolder).Any(folder => !folder.EndsWith(".tmp", StringComparison.Ordinal))
            && SessionFolders().Count == 0));

        var guided = await GuidedClient.StartAsync(http, "chinook", Token);
        using (var auto = await http.PostAsync(new Uri($"/api/sessions/{guided.SessionId}/auto", UriKind.Relative), null, Token))
        {
            auto.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        await WaitAsync(async () => (await guided.GetAsync("/knowledge-graph", Token)).GetProperty("status").GetString() == "completed");
        var quality = await http.GetFromJsonAsync<JsonElement>(new Uri($"/api/sessions/{guided.SessionId}/quality", UriKind.Relative), Token);
        var cache = app.Services.GetRequiredService<IKnowledgeGraphCache>();

        cache.GetType().GetProperty("Hits")!.GetValue(cache).ShouldBe(1);
        quality.GetProperty("constraints").GetInt32().ShouldBeGreaterThan(0);
        SessionFolders().Count.ShouldBe(1, "only this test's session; the warm-up deleted its hidden ones");
    }

    private List<string> SessionFolders() =>
        [.. Directory.EnumerateDirectories(factory.SessionsRoot).Where(folder => !folder.EndsWith(".kg-cache", StringComparison.Ordinal))];

    private static async Task WaitAsync(Func<Task<bool>> done)
    {
        var deadline = DateTimeOffset.UtcNow + Patience;
        while (!await done())
        {
            DateTimeOffset.UtcNow.ShouldBeLessThan(deadline, "timed out");
            await Task.Delay(TimeSpan.FromMilliseconds(250), Token);
        }
    }
}
