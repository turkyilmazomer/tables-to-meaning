namespace TablesToMeaning.Application.Ports;

/// <summary>A reference the schema does not declare, proposed by a language model; accepted only after a value-coverage check.</summary>
/// <param name="FromTable">Referencing table.</param>
/// <param name="FromColumn">Referencing column.</param>
/// <param name="ToTable">Referenced table.</param>
/// <param name="ToColumn">Referenced column (the target's key or a unique column).</param>
/// <param name="Confidence">The model's confidence (0–1).</param>
/// <param name="Rationale">The model's reason.</param>
/// <param name="Model">The model that proposed it.</param>
public sealed record ReferenceCandidate(
    string FromTable,
    string FromColumn,
    string ToTable,
    string ToColumn,
    double Confidence,
    string Rationale,
    string Model);
