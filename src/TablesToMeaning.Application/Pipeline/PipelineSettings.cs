namespace TablesToMeaning.Application.Pipeline;

/// <summary>Settings for ontology generation.</summary>
/// <param name="BaseIri">Base IRI; each session's ontology namespace is <c>{BaseIri}{sampleId}/</c>.</param>
public sealed record PipelineSettings(string BaseIri)
{
    /// <summary>Default base IRI from PLAN.md open decisions (to be replaced once a domain is chosen).</summary>
    public const string DefaultBaseIri = "https://example.org/tables-to-meaning/";

    /// <summary>Builds the ontology namespace for a session.</summary>
    /// <param name="namespaceSegment">Sample identifier or another stable segment.</param>
    /// <returns>The namespace IRI ending with <c>/</c>.</returns>
    public string NamespaceFor(string namespaceSegment) =>
        BaseIri.TrimEnd('/') + "/" + Uri.EscapeDataString(namespaceSegment) + "/";
}
