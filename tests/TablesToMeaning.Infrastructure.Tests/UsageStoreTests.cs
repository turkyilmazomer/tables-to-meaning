using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using TablesToMeaning.Application.Usage;
using TablesToMeaning.Infrastructure.Sessions;
using TablesToMeaning.Infrastructure.Usage;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class UsageStoreTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("op-usage-");

    [Fact]
    public async Task Counts_survive_a_round_trip_next_to_the_sessions()
    {
        var store = new FileUsageStore(Options.Create(new SessionStorageOptions { Root = _root.FullName }), new ConfigurationBuilder().Build());
        var token = TestContext.Current.CancellationToken;

        var empty = await store.LoadAsync(token);
        await store.SaveAsync([new UsageDay("2026-12-07", new Dictionary<string, long>(StringComparer.Ordinal) { ["mcp.queries.ran"] = 3 })], token);
        var loaded = await store.LoadAsync(token);

        empty.ShouldBeEmpty();
        File.Exists(Path.Combine(_root.FullName, "usage", "usage.json")).ShouldBeTrue();
        loaded.Single().Counts["mcp.queries.ran"].ShouldBe(3);
    }

    public void Dispose() => _root.Delete(recursive: true);
}
