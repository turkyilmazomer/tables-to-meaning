using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OntologyPlayground.Application.Ports;
using OntologyPlayground.Application.Querying;
using OntologyPlayground.Infrastructure.Serialization;

namespace OntologyPlayground.Infrastructure.Samples;

/// <summary>
/// Reads <c>samples/{id}/questions.json</c> and <c>samples/{id}/precomputed/queries.json</c>. Precomputed traces made
/// with another prompt version or for another database checksum are stale and ignored.
/// </summary>
internal sealed partial class FileQuestionCatalog(IOptions<SampleOptions> options, ILogger<FileQuestionCatalog> logger) : IQuestionCatalog
{
    /// <summary>File name of the questions.</summary>
    public const string QuestionsFileName = "questions.json";

    /// <summary>File name of the precomputed traces (under <c>precomputed/</c>).</summary>
    public const string PrecomputedFileName = "queries.json";

    private readonly ConcurrentDictionary<string, SampleQuestions?> _questions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, PrecomputedQueries?> _precomputed = new(StringComparer.Ordinal);

    public SampleQuestions? Find(string sampleId) => _questions.GetOrAdd(sampleId, id => Read<SampleQuestions>(Path.Combine(Folder(id), QuestionsFileName)));

    public PrecomputedQueries? Precomputed(string sampleId) => _precomputed.GetOrAdd(sampleId, LoadPrecomputed);

    /// <summary>Parses a questions file.</summary>
    /// <param name="json">The file content.</param>
    /// <returns>The questions.</returns>
    public static SampleQuestions? Parse(string json) => JsonSerializer.Deserialize<SampleQuestions>(json, JsonDefaults.Options);

    private PrecomputedQueries? LoadPrecomputed(string sampleId)
    {
        var folder = Folder(sampleId);
        var queries = Read<PrecomputedQueries>(Path.Combine(folder, "precomputed", PrecomputedFileName));
        if (queries is null)
        {
            return null;
        }

        var checksum = PrecomputedSuggestionRepository.ReadChecksum(Path.Combine(folder, "db.sqlite.sha256"));
        if (queries.PromptVersion != QueryPromptBuilder.Version || !string.Equals(queries.DatabaseChecksum, checksum, StringComparison.Ordinal))
        {
            LogStale(sampleId);
            return null;
        }

        return queries;
    }

    private string Folder(string sampleId) => Path.Combine(options.Value.Path, sampleId);

    private static T? Read<T>(string path)
        where T : class => File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonDefaults.Options) : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Precomputed queries for sample {SampleId} are stale (prompt version or database changed) and were ignored.")]
    private partial void LogStale(string sampleId);
}
