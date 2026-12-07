namespace TablesToMeaning.Domain;

/// <summary>Records how a fact was obtained and why it is believed.</summary>
/// <param name="Kind">The origin of the fact.</param>
/// <param name="Confidence">Optional confidence between 0 and 1.</param>
/// <param name="Evidence">Supporting evidence.</param>
/// <param name="Rationale">Optional free-text rationale.</param>
public sealed record Provenance(ProvenanceKind Kind, double? Confidence, IReadOnlyList<Evidence> Evidence, string? Rationale)
{
    /// <summary>Creates a direct-mapping provenance with one piece of evidence.</summary>
    /// <param name="evidence">The evidence for the mapping.</param>
    /// <returns>A provenance of kind <see cref="ProvenanceKind.DirectMapping"/>.</returns>
    public static Provenance Direct(Evidence evidence) => new(ProvenanceKind.DirectMapping, null, [evidence], null);
}
