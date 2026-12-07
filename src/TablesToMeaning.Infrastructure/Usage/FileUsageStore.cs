using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Usage;
using TablesToMeaning.Infrastructure.Sessions;

namespace TablesToMeaning.Infrastructure.Usage;

/// <summary>
/// The usage counts in one JSON file: <c>Usage:Path</c>, or <c>usage/usage.json</c> next to the sessions. Written to a
/// temporary file and moved, so a crash never leaves half a file.
/// </summary>
internal sealed class FileUsageStore(IOptions<SessionStorageOptions> sessions, IConfiguration configuration) : IUsageStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly string _path = configuration["Usage:Path"] is { Length: > 0 } configured
        ? Path.GetFullPath(configured)
        : Path.Combine(sessions.Value.ResolveRoot(), "usage", "usage.json");

    public async Task<IReadOnlyList<UsageDay>> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_path))
        {
            return [];
        }

        await using var stream = File.OpenRead(_path);
        return await JsonSerializer.DeserializeAsync<List<UsageDay>>(stream, Json, cancellationToken) ?? [];
    }

    public async Task SaveAsync(IReadOnlyList<UsageDay> days, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = $"{_path}.{Guid.NewGuid():N}.tmp";
        await using (var stream = File.Create(temporary))
        {
            await JsonSerializer.SerializeAsync(stream, days, Json, cancellationToken);
        }

        File.Move(temporary, _path, overwrite: true);
    }
}
