namespace TablesToMeaning.Application.Pipeline;

/// <summary>Stages of the ontology pipeline, in execution order.</summary>
public enum PipelineStage
{
    /// <summary>Validate and open the database.</summary>
    Ingest,

    /// <summary>Read tables, columns and declared foreign keys.</summary>
    Schema,

    /// <summary>Profile column values.</summary>
    Profile,

    /// <summary>Infer undeclared foreign keys.</summary>
    ForeignKeyInference,

    /// <summary>Load AI suggestions (precomputed for samples) and confirm their proposed references by value coverage.</summary>
    Suggestions,

    /// <summary>Map the schema to an ontology.</summary>
    DirectMapping,

    /// <summary>Serialize the ontology as RDF (Turtle).</summary>
    Projection,
}
