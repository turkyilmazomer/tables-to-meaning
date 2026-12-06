using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OntologyPlayground.Application.Llm;
using OntologyPlayground.Application.Ports;
using OntologyPlayground.Domain.Suggestions;
using OntologyPlayground.Infrastructure.Serialization;

namespace OntologyPlayground.Infrastructure.Samples;

/// <summary>
/// Reads <c>samples/{id}/precomputed/llm-full.json</c> or <c>llm-schema-only.json</c>. Suggestions made for another
/// database checksum or prompt version are stale and ignored.
/// </summary>
internal sealed partial class PrecomputedSuggestionRepository(
    IOptions<SampleOptions> options,
    ILogger<PrecomputedSuggestionRepository> logger) : IPrecomputedSuggestions
{
    private readonly ConcurrentDictionary<(string, LlmDataPolicy), LlmSuggestionSet?> _cache = new();

    /// <summary>File name for a data policy.</summary>
    /// <param name="policy">The policy.</param>
    /// <returns>The file name.</returns>
    public static string FileName(LlmDataPolicy policy) => policy == LlmDataPolicy.Full ? "llm-full.json" : "llm-schema-only.json";

    public Task<LlmSuggestionSet?> FindAsync(string sampleId, LlmDataPolicy policy, CancellationToken cancellationToken) =>
        Task.FromResult(_cache.GetOrAdd((sampleId, policy), key => Load(key.Item1, key.Item2)));

    private LlmSuggestionSet? Load(string sampleId, LlmDataPolicy policy)
    {
        var folder = Path.Combine(options.Value.Path, sampleId);
        var path = Path.Combine(folder, "precomputed", FileName(policy));
        if (!File.Exists(path))
        {
            return null;
        }

        var set = JsonSerializer.Deserialize<LlmSuggestionSet>(File.ReadAllText(path), JsonDefaults.Options);
        var checksum = ReadChecksum(Path.Combine(folder, "db.sqlite.sha256"));
        if (set is null || set.Run.PromptVersion != PromptBuilder.Version || !string.Equals(set.Run.DatabaseChecksum, checksum, StringComparison.Ordinal))
        {
            LogStale(sampleId, FileName(policy));
            return null;
        }

        return set;
    }

    /// <summary>Reads the checksum from a <c>.sha256</c> file (the first word).</summary>
    /// <param name="path">The file.</param>
    /// <returns>The checksum, or null when the file is missing.</returns>
    public static string? ReadChecksum(string path) =>
        File.Exists(path) ? File.ReadAllText(path).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Precomputed suggestions {File} for sample {SampleId} are stale (prompt version or database changed) and were ignored.")]
    private partial void LogStale(string sampleId, string file);
}
