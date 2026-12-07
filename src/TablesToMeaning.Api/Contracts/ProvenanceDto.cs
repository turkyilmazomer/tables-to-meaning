using TablesToMeaning.Domain;

namespace TablesToMeaning.Api.Contracts;

/// <summary>Provenance of a fact.</summary>
/// <param name="Kind">Origin kind.</param>
/// <param name="Confidence">Optional confidence (0–1).</param>
/// <param name="Evidence">Supporting evidence.</param>
/// <param name="Rationale">Optional rationale.</param>
public sealed record ProvenanceDto(ProvenanceKind Kind, double? Confidence, IReadOnlyList<EvidenceDto> Evidence, string? Rationale)
{
    /// <summary>Maps a provenance.</summary>
    /// <param name="provenance">The provenance.</param>
    /// <returns>The DTO.</returns>
    public static ProvenanceDto From(Provenance provenance) => new(
        provenance.Kind,
        provenance.Confidence,
        [.. provenance.Evidence.Select(evidence => new EvidenceDto(evidence.Kind, evidence.Description, evidence.Value, evidence.Code, evidence.Parameters))],
        provenance.Rationale);
}

/// <summary>One piece of evidence.</summary>
/// <param name="Kind">Evidence kind.</param>
/// <param name="Description">Explanation.</param>
/// <param name="Value">Optional numeric value.</param>
/// <param name="Code">Reason code the UI words from its resources (<c>reason.{code}</c>); null for free text.</param>
/// <param name="Parameters">Values for the code's placeholders.</param>
public sealed record EvidenceDto(string Kind, string Description, double? Value, string? Code = null, IReadOnlyDictionary<string, string>? Parameters = null);
