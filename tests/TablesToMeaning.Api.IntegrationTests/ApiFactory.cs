using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Api.IntegrationTests;

/// <summary>
/// Test host for the API: a temporary web root with a minimal SPA <c>index.html</c>, the repository's samples
/// and a temporary sessions folder.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string IndexMarker = "tables-to-meaning-test-index";

    private readonly DirectoryInfo _webRoot = Directory.CreateTempSubdirectory("op-webroot-");
    private readonly DirectoryInfo _sessions = Directory.CreateTempSubdirectory("op-api-sessions-");

    public string SessionsRoot => _sessions.FullName;

    public const string NotFoundMarker = "tables-to-meaning-test-404";

    public ApiFactory()
    {
        File.WriteAllText(Path.Combine(_webRoot.FullName, "index.html"), $"<!DOCTYPE html><html><body>{IndexMarker}</body></html>");
        File.WriteAllText(Path.Combine(_webRoot.FullName, "404.html"), $"<!DOCTYPE html><html><body>{NotFoundMarker}</body></html>");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder
            .UseWebRoot(_webRoot.FullName)
            .UseEnvironment("Testing")
            .UseSetting("Samples:Path", RepositoryPaths.Samples)
            .UseSetting("Sessions:Root", _sessions.FullName)
            .UseSetting("RateLimits:SessionsPerMinute", "10000")
            .UseSetting("RateLimits:QueriesPerMinute", "10000")
            .UseSetting("KnowledgeGraph:WarmCache", "false");

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        DeleteTemporaryFolders();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        DeleteTemporaryFolders();
    }

    /// <summary>
    /// Deletes the temporary folders. A knowledge graph build started by a test can still be finishing its files when the
    /// host stops, so a busy folder is retried a few times and then left to the system's temporary cleanup.
    /// </summary>
    private void DeleteTemporaryFolders()
    {
        const int attempts = 5;
        foreach (var directory in new[] { _webRoot, _sessions })
        {
            for (var attempt = 1; attempt <= attempts; attempt++)
            {
                directory.Refresh();
                if (!directory.Exists)
                {
                    break;
                }

                try
                {
                    directory.Delete(recursive: true);
                    break;
                }
                catch (IOException) when (attempt < attempts)
                {
                    Thread.Sleep(TimeSpan.FromMilliseconds(200 * attempt));
                }
                catch (IOException)
                {
                    // Left for the system's temporary cleanup.
                }
            }
        }
    }
}
