namespace TablesToMeaning.Application.Sessions;

/// <summary>Artifacts a pipeline run stores in the session workspace.</summary>
public enum SessionArtifact
{
    /// <summary>The schema with declared and inferred foreign keys.</summary>
    Schema,

    /// <summary>Column profiles.</summary>
    Profiles,

    /// <summary>The ontology model.</summary>
    Ontology,

    /// <summary>The ontology serialized as Turtle.</summary>
    OntologyTurtle,

    /// <summary>Guided flow state (current step, decisions).</summary>
    Guided,

    /// <summary>AI suggestions (precomputed or generated) and how they were produced.</summary>
    Suggestions,

    /// <summary>Values of metric definitions on the session database (cache for step 4).</summary>
    MetricValues,

    /// <summary>Knowledge graph build status, stages and counts.</summary>
    KnowledgeGraph,

    /// <summary>The R2RML mapping (Turtle).</summary>
    Mapping,

    /// <summary>The SHACL shapes (Turtle).</summary>
    Shapes,

    /// <summary>Inferred triples with their rules and premises.</summary>
    Inferences,

    /// <summary>The quality report built from the SHACL results.</summary>
    Quality,

    /// <summary>The SHACL validation report (Turtle).</summary>
    QualityTurtle,

    /// <summary>Individuals and relationships per class, for the Instances view.</summary>
    Instances,

    /// <summary>Questions asked in step 5 and their traces (most recent last).</summary>
    Queries,

    /// <summary>The SHA-256 hash of the session's agent connection code (never the code itself).</summary>
    AgentCode,
}
