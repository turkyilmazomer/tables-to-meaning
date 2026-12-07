using TablesToMeaning.Domain.Shapes;

namespace TablesToMeaning.Application.KnowledgeGraph;

/// <summary>Knowledge graph limits.</summary>
/// <param name="MaxTriples">Most triples in the knowledge graph: ontology, asserted and inferred together.</param>
/// <param name="QueryTimeout">How long one materialization query may run.</param>
public sealed record KnowledgeGraphSettings(long MaxTriples, TimeSpan QueryTimeout)
{
    /// <summary>The PLAN.md limit.</summary>
    public const long DefaultMaxTriples = 200_000;

    /// <summary>Default materialization query timeout in seconds.</summary>
    public const int DefaultQueryTimeoutSeconds = 60;

    /// <summary>Gets the defaults (200,000 triples, 60 seconds per query).</summary>
    public static KnowledgeGraphSettings Default { get; } = new(DefaultMaxTriples, TimeSpan.FromSeconds(DefaultQueryTimeoutSeconds));
}

/// <summary>SQL guard limits for interactive queries (metric checks, and questions in step 5).</summary>
/// <param name="Timeout">How long a query may run.</param>
/// <param name="MaxRows">Rows returned at most.</param>
public sealed record SqlGuardSettings(TimeSpan Timeout, int MaxRows)
{
    /// <summary>Default row limit.</summary>
    public const int DefaultMaxRows = 500;

    /// <summary>Default timeout in seconds.</summary>
    public const int DefaultTimeoutSeconds = 2;

    /// <summary>Gets the defaults (2 seconds, 500 rows).</summary>
    public static SqlGuardSettings Default { get; } = new(TimeSpan.FromSeconds(DefaultTimeoutSeconds), DefaultMaxRows);
}

/// <summary>Status of a session's knowledge graph.</summary>
public enum KnowledgeGraphStatus
{
    /// <summary>Not built yet (step 3 not completed).</summary>
    NotStarted,

    /// <summary>Waiting in the build queue.</summary>
    Queued,

    /// <summary>Being built.</summary>
    Running,

    /// <summary>Built (possibly stopped at the triple limit; see <see cref="KnowledgeGraphState.LimitReached"/>).</summary>
    Completed,

    /// <summary>The build failed.</summary>
    Failed,
}

/// <summary>Stages of a knowledge graph build, in order.</summary>
public enum KnowledgeGraphStage
{
    /// <summary>Generate the R2RML mapping.</summary>
    Mapping,

    /// <summary>Generate the SHACL shapes.</summary>
    Shapes,

    /// <summary>Apply the mapping to the database.</summary>
    Materialization,

    /// <summary>Run the reasoning rules.</summary>
    Reasoning,

    /// <summary>Validate against the shapes.</summary>
    Validation,
}

/// <summary>A finished stage with its counts.</summary>
/// <param name="Stage">The stage.</param>
/// <param name="Counts">Summary counts.</param>
public sealed record KnowledgeGraphStageResult(KnowledgeGraphStage Stage, IReadOnlyDictionary<string, long> Counts);

/// <summary>Where a session's knowledge graph build stands.</summary>
/// <param name="Status">Status.</param>
/// <param name="Stages">Finished stages, in order.</param>
/// <param name="OntologyTriples">Triples of the ontology itself.</param>
/// <param name="AssertedTriples">Triples materialized from the database.</param>
/// <param name="InferredTriples">Triples the reasoner inferred.</param>
/// <param name="Limit">The triple limit.</param>
/// <param name="LimitReached">The limit stopped materialization or reasoning (or the estimate prevented materialization).</param>
/// <param name="LimitStage">The stage the limit stopped.</param>
/// <param name="Message">A user-safe message (failure or limit).</param>
public sealed record KnowledgeGraphState(
    KnowledgeGraphStatus Status,
    IReadOnlyList<KnowledgeGraphStageResult> Stages,
    long OntologyTriples,
    long AssertedTriples,
    long InferredTriples,
    long Limit,
    bool LimitReached,
    KnowledgeGraphStage? LimitStage,
    string? Message)
{
    /// <summary>Gets the state of a session whose graph was never built.</summary>
    /// <param name="limit">The triple limit.</param>
    /// <returns>The state.</returns>
    public static KnowledgeGraphState NotStarted(long limit) => new(KnowledgeGraphStatus.NotStarted, [], 0, 0, 0, limit, false, null, null);

    /// <summary>Gets the total number of triples.</summary>
    public long TotalTriples => OntologyTriples + AssertedTriples + InferredTriples;
}

/// <summary>The quality panel: SHACL findings grouped by constraint.</summary>
/// <param name="Shapes">Node shapes.</param>
/// <param name="Constraints">Constraints (property shapes).</param>
/// <param name="Groups">Findings per constraint, most severe first.</param>
/// <param name="PartialGraph">The graph was cut at the triple limit, so findings may be incomplete.</param>
public sealed record QualityReport(int Shapes, int Constraints, IReadOnlyList<QualityGroup> Groups, bool PartialGraph)
{
    /// <summary>Gets the number of findings with severity Violation.</summary>
    public int Violations => Groups.Where(group => group.Severity == ShapeSeverity.Violation).Sum(group => group.Count);

    /// <summary>Gets the number of findings with severity Warning.</summary>
    public int Warnings => Groups.Where(group => group.Severity == ShapeSeverity.Warning).Sum(group => group.Count);
}

/// <summary>The findings of one constraint.</summary>
/// <param name="ConstraintId">The constraint.</param>
/// <param name="Severity">Severity.</param>
/// <param name="Source">Where the constraint comes from.</param>
/// <param name="InferredFromData">The constraint was inferred from the data (shown as "Inferred from data").</param>
/// <param name="ClassId">The class.</param>
/// <param name="ClassLabel">The class label.</param>
/// <param name="Table">The table.</param>
/// <param name="Column">The column, if the constraint is on one.</param>
/// <param name="Path">The property local name.</param>
/// <param name="FilledShare">Share of rows with a value (usually-filled constraints).</param>
/// <param name="Count">Findings.</param>
/// <param name="Rows">The related rows (at most <see cref="QualityReportBuilder.MaxRowsPerGroup"/>).</param>
/// <param name="Note">The walkthrough's note on this column (Explore path), added when the report is read.</param>
public sealed record QualityGroup(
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
    IReadOnlyList<QualityRow> Rows,
    string? Note = null);

/// <summary>A row a finding is about.</summary>
/// <param name="Key">The row's key (as in the individual's IRI).</param>
/// <param name="Value">The offending value, if any.</param>
public sealed record QualityRow(string Key, string? Value);

/// <summary>Individuals of every class and the relationships among them (the Instances view).</summary>
/// <param name="Classes">One entry per class that has individuals.</param>
public sealed record InstanceIndex(IReadOnlyList<InstanceGraph> Classes);

/// <summary>Individuals of one class (at most <see cref="InstanceIndexBuilder.MaxNodes"/>) and the relationships among them.</summary>
/// <param name="ClassId">The class.</param>
/// <param name="Total">All individuals of the class.</param>
/// <param name="Nodes">The individuals shown.</param>
/// <param name="Edges">Relationships between them, asserted and inferred.</param>
public sealed record InstanceGraph(string ClassId, int Total, IReadOnlyList<InstanceNode> Nodes, IReadOnlyList<InstanceEdge> Edges);

/// <summary>An individual.</summary>
/// <param name="Iri">IRI.</param>
/// <param name="Key">Key, as in the IRI.</param>
/// <param name="Label">Readable label (a name column when there is one, otherwise the key).</param>
public sealed record InstanceNode(string Iri, string Key, string Label);

/// <summary>A relationship between two individuals.</summary>
/// <param name="TripleId">The triple identifier (for "Why?").</param>
/// <param name="Source">Subject IRI.</param>
/// <param name="Target">Object IRI.</param>
/// <param name="PropertyId">Property local name.</param>
/// <param name="PropertyLabel">Property label.</param>
/// <param name="Inferred">Inferred by the reasoner (drawn dashed).</param>
/// <param name="RuleId">The rule, for inferred edges.</param>
public sealed record InstanceEdge(string TripleId, string Source, string Target, string PropertyId, string PropertyLabel, bool Inferred, string? RuleId);
