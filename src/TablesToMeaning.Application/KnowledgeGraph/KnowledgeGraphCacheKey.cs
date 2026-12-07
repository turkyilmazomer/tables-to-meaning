using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Domain.Guided;

namespace TablesToMeaning.Application.KnowledgeGraph;

/// <summary>
/// The cache key of a knowledge graph: the sample, the ontology namespace (so a new <c>Ontology:BaseIri</c> never restores
/// a graph with the old IRIs from a volume), its schema (with the AI-proposed references it accepted), every
/// decision's step, item and value (not who made it), and the triple limit. Same key, same knowledge graph.
/// </summary>
public static class KnowledgeGraphCacheKey
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Computes the key.</summary>
    /// <param name="sampleId">The bundled sample.</param>
    /// <param name="ontologyNamespace">The namespace of the session's ontology.</param>
    /// <param name="schema">The session's schema and profiles.</param>
    /// <param name="state">The decisions.</param>
    /// <param name="maxTriples">The triple limit.</param>
    /// <returns>A hex SHA-256.</returns>
    public static string For(string sampleId, string ontologyNamespace, SessionSchema schema, GuidedSessionState state, long maxTriples)
    {
        var decisions = state.Decisions
            .OrderBy(decision => decision.Step)
            .ThenBy(decision => decision.TargetId, StringComparer.Ordinal)
            .Select(decision => new { decision.Step, decision.TargetId, decision.Value });
        var text = JsonSerializer.Serialize(new { sampleId, ontologyNamespace, schema, decisions, maxTriples }, Json);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
