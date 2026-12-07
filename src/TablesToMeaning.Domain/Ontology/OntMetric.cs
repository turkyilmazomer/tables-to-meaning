namespace TablesToMeaning.Domain.Ontology;

/// <summary>A certified business metric definition (defined in the guided flow, step 4).</summary>
/// <param name="Id">Metric identifier.</param>
/// <param name="Label">Human-readable label.</param>
/// <param name="Description">What the metric means.</param>
/// <param name="SqlExpression">The SQL expression that computes the metric.</param>
/// <param name="UsesPropertyIds">Properties the expression depends on.</param>
/// <param name="Provenance">How the definition was obtained.</param>
/// <param name="GrainClassId">The class whose individuals are counted once (the grain table).</param>
/// <param name="Format">Display format.</param>
/// <param name="Value">The value on the source database when it was certified.</param>
public sealed record OntMetric(
    string Id,
    string Label,
    string Description,
    string SqlExpression,
    IReadOnlyList<string> UsesPropertyIds,
    Provenance Provenance,
    string GrainClassId = "",
    Guided.MetricFormat Format = Guided.MetricFormat.Number,
    double? Value = null);
