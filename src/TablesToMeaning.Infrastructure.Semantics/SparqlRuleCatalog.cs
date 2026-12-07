using System.Collections.Concurrent;
using TablesToMeaning.Application.Ports;

namespace TablesToMeaning.Infrastructure.Semantics;

/// <summary>Reads the rules' SPARQL definitions from the embedded <c>Rules/{id}.rq</c> files.</summary>
internal sealed class SparqlRuleCatalog : IRuleCatalog
{
    private static readonly ConcurrentDictionary<string, string?> Cache = new(StringComparer.Ordinal);

    public string? Definition(string ruleId) => Cache.GetOrAdd(ruleId, Load);

    private static string? Load(string ruleId)
    {
        using var stream = typeof(SparqlRuleCatalog).Assembly.GetManifestResourceStream($"Rules.{ruleId}.rq");
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
