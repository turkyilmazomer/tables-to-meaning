using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Samples;
using TablesToMeaning.Infrastructure.Serialization;

namespace TablesToMeaning.Infrastructure.Samples;

/// <summary>Reads <c>samples/*/sample.json</c> once; a sample is listed only if its id matches its folder and its database exists.</summary>
internal sealed partial class FileSampleCatalog : ISampleCatalog
{
    private const string ManifestFileName = "sample.json";
    private readonly Lazy<IReadOnlyList<SampleInfo>> _samples;
    private readonly ILogger<FileSampleCatalog> _logger;

    public FileSampleCatalog(IOptions<SampleOptions> options, ILogger<FileSampleCatalog> logger)
    {
        _logger = logger;
        var root = options.Value.Path;
        _samples = new Lazy<IReadOnlyList<SampleInfo>>(() => Load(root));
    }

    public IReadOnlyList<SampleInfo> List() => _samples.Value;

    public SampleInfo? Find(string sampleId) =>
        _samples.Value.FirstOrDefault(sample => string.Equals(sample.Id, sampleId, StringComparison.Ordinal));

    private List<SampleInfo> Load(string root)
    {
        if (!Directory.Exists(root))
        {
            LogMissingRoot(root);
            return [];
        }

        return [.. Directory.EnumerateDirectories(root)
            .Select(TryLoadSample)
            .OfType<SampleInfo>()
            .OrderBy(sample => sample.Id, StringComparer.Ordinal)];
    }

    private SampleInfo? TryLoadSample(string folder)
    {
        var manifestPath = Path.Combine(folder, ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            return null;
        }

        var manifest = JsonSerializer.Deserialize<SampleManifest>(File.ReadAllText(manifestPath), JsonDefaults.Options);
        var folderName = Path.GetFileName(folder);
        if (manifest is null || !string.Equals(manifest.Id, folderName, StringComparison.Ordinal))
        {
            LogInvalidSample(folderName);
            return null;
        }

        var databasePath = Path.GetFullPath(Path.Combine(folder, manifest.Database));
        if (!databasePath.StartsWith(Path.GetFullPath(folder), StringComparison.Ordinal) || !File.Exists(databasePath))
        {
            LogInvalidSample(folderName);
            return null;
        }

        return new SampleInfo(manifest.Id, manifest.Title, manifest.Description, manifest.License, manifest.Attribution, databasePath, manifest.Synthetic);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Samples folder {Root} does not exist; no samples are available.")]
    private partial void LogMissingRoot(string root);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sample folder {Folder} has an invalid sample.json or missing database; skipped.")]
    private partial void LogInvalidSample(string folder);

    private sealed record SampleManifest(string Id, string Title, string Description, string Database, string License, string Attribution, bool Synthetic = false);
}
