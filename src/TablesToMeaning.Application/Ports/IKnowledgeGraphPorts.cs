using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Mapping;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Shapes;

namespace TablesToMeaning.Application.Ports;

/// <summary>Writes the R2RML mapping as Turtle.</summary>
public interface IMappingGenerator
{
    /// <summary>Serializes the mapping.</summary>
    /// <param name="mapping">The mapping.</param>
    /// <returns>R2RML Turtle.</returns>
    string ToTurtle(MappingModel mapping);
}

/// <summary>Writes SHACL shapes as Turtle.</summary>
public interface IShapeGenerator
{
    /// <summary>Serializes the shapes.</summary>
    /// <param name="shapes">The shapes.</param>
    /// <returns>SHACL Turtle.</returns>
    string ToTurtle(ShapeModel shapes);
}

/// <summary>Result of materializing the mapping.</summary>
/// <param name="Triples">The asserted triples.</param>
/// <param name="Truncated">The limit was reached; later rows were not materialized.</param>
public sealed record MaterializationResult(IReadOnlyList<GraphTriple> Triples, bool Truncated);

/// <summary>Applies the R2RML mapping to the session database.</summary>
public interface IMaterializer
{
    /// <summary>Materializes the mapping.</summary>
    /// <param name="databasePath">The session database.</param>
    /// <param name="mapping">The mapping.</param>
    /// <param name="limit">Most triples to produce.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The triples.</returns>
    Task<MaterializationResult> MaterializeAsync(string databasePath, MappingModel mapping, long limit, CancellationToken cancellationToken);
}

/// <summary>Result of reasoning.</summary>
/// <param name="Inferred">Inferred triples with their rules and premises.</param>
/// <param name="Rounds">Rounds until no rule produced anything new (or the limit stopped it).</param>
/// <param name="Truncated">The limit stopped reasoning; some inferences are missing.</param>
public sealed record ReasoningResult(IReadOnlyList<InferredTriple> Inferred, int Rounds, bool Truncated);

/// <summary>A rule reasoner over the ontology and the asserted triples (an OWL 2 RL subset).</summary>
public interface IReasoner
{
    /// <summary>Counts the ontology's own triples (they count towards the triple limit).</summary>
    /// <param name="ontology">The ontology.</param>
    /// <returns>The number of triples.</returns>
    int CountOntologyTriples(OntologyModel ontology);

    /// <summary>Runs the rules to a fixed point.</summary>
    /// <param name="ontology">The ontology.</param>
    /// <param name="asserted">Asserted triples.</param>
    /// <param name="capacity">Most triples that may be inferred.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The inferences.</returns>
    Task<ReasoningResult> ReasonAsync(OntologyModel ontology, IReadOnlyList<GraphTriple> asserted, long capacity, CancellationToken cancellationToken);
}

/// <summary>One SHACL validation result.</summary>
/// <param name="ConstraintId">The constraint (property shape) that failed.</param>
/// <param name="FocusNode">The individual.</param>
/// <param name="Value">The offending value, if any.</param>
public sealed record ShapeFinding(string ConstraintId, string FocusNode, string? Value);

/// <summary>SHACL validation output.</summary>
/// <param name="Findings">Results traced back to constraints.</param>
/// <param name="ReportTurtle">The SHACL validation report as Turtle.</param>
public sealed record ValidationOutcome(IReadOnlyList<ShapeFinding> Findings, string ReportTurtle);

/// <summary>Validates the knowledge graph against the shapes.</summary>
public interface IShaclValidator
{
    /// <summary>Validates the ontology, asserted and inferred triples.</summary>
    /// <param name="shapes">The shapes.</param>
    /// <param name="ontology">The ontology.</param>
    /// <param name="asserted">Asserted triples.</param>
    /// <param name="inferred">Inferred triples.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The findings.</returns>
    Task<ValidationOutcome> ValidateAsync(
        ShapeModel shapes,
        OntologyModel ontology,
        IReadOnlyList<GraphTriple> asserted,
        IReadOnlyList<InferredTriple> inferred,
        CancellationToken cancellationToken);
}

/// <summary>Schedules knowledge graph builds in the background.</summary>
public interface IKnowledgeGraphScheduler
{
    /// <summary>Queues a build for a session.</summary>
    /// <param name="sessionId">The session.</param>
    /// <returns>Whether it was queued.</returns>
    bool TrySchedule(Sessions.SessionId sessionId);
}
