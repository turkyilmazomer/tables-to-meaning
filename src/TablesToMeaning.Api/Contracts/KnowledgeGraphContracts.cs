using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.UseCases;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Shapes;

namespace TablesToMeaning.Api.Contracts;

/// <summary>Where the knowledge graph build stands.</summary>
/// <param name="Status">Status.</param>
/// <param name="Stages">Finished stages with their counts.</param>
/// <param name="OntologyTriples">Ontology triples.</param>
/// <param name="AssertedTriples">Materialized triples.</param>
/// <param name="InferredTriples">Inferred triples.</param>
/// <param name="TotalTriples">All triples.</param>
/// <param name="Limit">The triple limit.</param>
/// <param name="LimitReached">The limit stopped a stage.</param>
/// <param name="LimitStage">The stage it stopped.</param>
/// <param name="Message">A user-safe message.</param>
public sealed record KnowledgeGraphDto(
    KnowledgeGraphStatus Status,
    IReadOnlyList<KnowledgeGraphStageDto> Stages,
    long OntologyTriples,
    long AssertedTriples,
    long InferredTriples,
    long TotalTriples,
    long Limit,
    bool LimitReached,
    KnowledgeGraphStage? LimitStage,
    string? Message)
{
    /// <summary>Maps a state.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The DTO.</returns>
    public static KnowledgeGraphDto From(KnowledgeGraphState state) => new(
        state.Status,
        [.. state.Stages.Select(stage => new KnowledgeGraphStageDto(stage.Stage, stage.Counts))],
        state.OntologyTriples,
        state.AssertedTriples,
        state.InferredTriples,
        state.TotalTriples,
        state.Limit,
        state.LimitReached,
        state.LimitStage,
        state.Message);
}

/// <summary>A finished stage.</summary>
/// <param name="Stage">The stage.</param>
/// <param name="Counts">Summary counts.</param>
public sealed record KnowledgeGraphStageDto(KnowledgeGraphStage Stage, IReadOnlyDictionary<string, long> Counts);

/// <summary>The quality panel.</summary>
/// <param name="Shapes">Node shapes.</param>
/// <param name="Constraints">Constraints.</param>
/// <param name="Violations">Findings with severity Violation.</param>
/// <param name="Warnings">Findings with severity Warning.</param>
/// <param name="PartialGraph">The graph was cut at the triple limit.</param>
/// <param name="Groups">Findings per constraint.</param>
public sealed record QualityReportDto(int Shapes, int Constraints, int Violations, int Warnings, bool PartialGraph, IReadOnlyList<QualityGroupDto> Groups)
{
    /// <summary>Maps a report.</summary>
    /// <param name="report">The report.</param>
    /// <returns>The DTO.</returns>
    public static QualityReportDto From(QualityReport report) => new(
        report.Shapes,
        report.Constraints,
        report.Violations,
        report.Warnings,
        report.PartialGraph,
        [.. report.Groups.Select(group => new QualityGroupDto(
            group.ConstraintId,
            group.Severity,
            group.Source,
            group.InferredFromData,
            group.ClassId,
            group.ClassLabel,
            group.Table,
            group.Column,
            group.Path,
            group.FilledShare,
            group.Count,
            [.. group.Rows.Select(row => new QualityRowDto(row.Key, row.Value))],
            group.Note))]);
}

/// <summary>Findings of one constraint.</summary>
/// <param name="ConstraintId">The constraint.</param>
/// <param name="Severity">Severity.</param>
/// <param name="Source">Where the constraint comes from.</param>
/// <param name="InferredFromData">Inferred from the data (labelled so in the panel).</param>
/// <param name="ClassId">Class.</param>
/// <param name="ClassLabel">Class label.</param>
/// <param name="Table">Table.</param>
/// <param name="Column">Column.</param>
/// <param name="Path">Property local name.</param>
/// <param name="FilledShare">Share of rows with a value (usually-filled constraints).</param>
/// <param name="Count">Findings.</param>
/// <param name="Rows">Related rows.</param>
/// <param name="Note">Walkthrough note (Explore path).</param>
public sealed record QualityGroupDto(
    string ConstraintId,
    ShapeSeverity Severity,
    ConstraintSource Source,
    bool InferredFromData,
    string ClassId,
    string ClassLabel,
    string Table,
    string? Column,
    string Path,
    double? FilledShare,
    int Count,
    IReadOnlyList<QualityRowDto> Rows,
    string? Note);

/// <summary>A related row.</summary>
/// <param name="Key">Row key.</param>
/// <param name="Value">Offending value.</param>
public sealed record QualityRowDto(string Key, string? Value);

/// <summary>Individuals of a class and the relationships among them.</summary>
/// <param name="ClassId">The class.</param>
/// <param name="Total">All individuals.</param>
/// <param name="Nodes">Individuals shown.</param>
/// <param name="Edges">Relationships, asserted and inferred.</param>
public sealed record InstanceGraphDto(string ClassId, int Total, IReadOnlyList<InstanceNodeDto> Nodes, IReadOnlyList<InstanceEdgeDto> Edges)
{
    /// <summary>Maps a graph.</summary>
    /// <param name="graph">The graph.</param>
    /// <returns>The DTO.</returns>
    public static InstanceGraphDto From(InstanceGraph graph) => new(
        graph.ClassId,
        graph.Total,
        [.. graph.Nodes.Select(node => new InstanceNodeDto(node.Iri, node.Key, node.Label))],
        [.. graph.Edges.Select(edge => new InstanceEdgeDto(edge.TripleId, edge.Source, edge.Target, edge.PropertyId, edge.PropertyLabel, edge.Inferred, edge.RuleId))]);
}

/// <summary>An individual.</summary>
/// <param name="Iri">IRI.</param>
/// <param name="Key">Key.</param>
/// <param name="Label">Label.</param>
public sealed record InstanceNodeDto(string Iri, string Key, string Label);

/// <summary>A relationship between individuals.</summary>
/// <param name="TripleId">Triple id (for "Why?").</param>
/// <param name="Source">Subject IRI.</param>
/// <param name="Target">Object IRI.</param>
/// <param name="PropertyId">Property local name.</param>
/// <param name="PropertyLabel">Property label.</param>
/// <param name="Inferred">Inferred (drawn dashed).</param>
/// <param name="RuleId">Rule, for inferred edges.</param>
public sealed record InstanceEdgeDto(string TripleId, string Source, string Target, string PropertyId, string PropertyLabel, bool Inferred, string? RuleId);

/// <summary>A triple.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Subject">Subject IRI.</param>
/// <param name="Predicate">Predicate IRI.</param>
/// <param name="Value">Object IRI or literal value.</param>
/// <param name="IsLiteral">The object is a literal.</param>
public sealed record TripleDto(string Id, string Subject, string Predicate, string Value, bool IsLiteral)
{
    /// <summary>Maps a triple.</summary>
    /// <param name="triple">The triple.</param>
    /// <returns>The DTO.</returns>
    public static TripleDto From(GraphTriple triple) => new(triple.Id, triple.Subject, triple.Predicate, triple.Value.Value, !triple.Value.IsIri);
}

/// <summary>The explanation of an inferred triple. Explanation texts come from the UI resources (rule id and parameters).</summary>
/// <param name="Triple">The inferred triple.</param>
/// <param name="Rule">The rule id.</param>
/// <param name="Parameters">Rule parameters (IRIs).</param>
/// <param name="Round">Reasoning round.</param>
/// <param name="Premises">The premises.</param>
/// <param name="Labels">Readable labels for every IRI involved.</param>
/// <param name="RuleDefinition">The rule's readable SPARQL definition.</param>
public sealed record WhyDto(TripleDto Triple, string Rule, IReadOnlyDictionary<string, string> Parameters, int Round, IReadOnlyList<PremiseDto> Premises, IReadOnlyDictionary<string, string> Labels, string? RuleDefinition)
{
    /// <summary>Maps an explanation.</summary>
    /// <param name="view">The explanation.</param>
    /// <returns>The DTO.</returns>
    public static WhyDto From(WhyView view) => new(
        TripleDto.From(view.Inference.Triple),
        view.Inference.RuleId,
        view.Inference.Parameters,
        view.Inference.Round,
        [.. view.Premises.Select(premise => new PremiseDto(
            TripleDto.From(premise.Premise.Triple),
            premise.Premise.Origin,
            premise.Premise.RuleId,
            premise.Source is null ? null : new PremiseSourceDto(premise.Source.Table, premise.Source.Key, premise.Source.Column),
            premise.Decision is null ? null : new DecisionReferenceDto(premise.Decision.Step, premise.Decision.TargetId)))],
        view.Labels,
        view.RuleDefinition);
}

/// <summary>A premise.</summary>
/// <param name="Triple">The triple.</param>
/// <param name="Origin">Asserted, ontology or inferred.</param>
/// <param name="Rule">The rule that inferred it (inferred premises).</param>
/// <param name="Source">Database row and column (asserted premises).</param>
/// <param name="Decision">Guided decision (ontology premises).</param>
public sealed record PremiseDto(TripleDto Triple, TripleOrigin Origin, string? Rule, PremiseSourceDto? Source, DecisionReferenceDto? Decision);

/// <summary>A database row and column.</summary>
/// <param name="Table">Table.</param>
/// <param name="Key">Row key.</param>
/// <param name="Column">Column.</param>
public sealed record PremiseSourceDto(string Table, string Key, string? Column);

/// <summary>A guided decision.</summary>
/// <param name="Step">Step.</param>
/// <param name="TargetId">Item.</param>
public sealed record DecisionReferenceDto(GuidedStepKind Step, string TargetId);
