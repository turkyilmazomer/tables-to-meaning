namespace TablesToMeaning.Application.Ports;

/// <summary>Readable definitions of the reasoning rules (SPARQL), shown in "Why?".</summary>
public interface IRuleCatalog
{
    /// <summary>Returns a rule's SPARQL definition.</summary>
    /// <param name="ruleId">The rule id (for example <c>prp-trp</c>).</param>
    /// <returns>The definition, or <see langword="null"/> for an unknown rule.</returns>
    string? Definition(string ruleId);
}
