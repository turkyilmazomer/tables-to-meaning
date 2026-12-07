using TablesToMeaning.Application.Ports;

namespace TablesToMeaning.Application.Pipeline;

/// <summary>The data-processing ports the pipeline stages call, grouped to keep the pipeline's dependencies small.</summary>
/// <param name="Ingestor">Database validation.</param>
/// <param name="SchemaReader">Schema reading.</param>
/// <param name="Profiler">Column profiling.</param>
/// <param name="ForeignKeyInferrer">Foreign key inference.</param>
/// <param name="Projector">RDF projection.</param>
/// <param name="Precomputed">Precomputed AI suggestions for samples.</param>
public sealed record PipelineAdapters(
    IDatabaseIngestor Ingestor,
    ISchemaReader SchemaReader,
    IProfiler Profiler,
    IForeignKeyInferrer ForeignKeyInferrer,
    IOntologyProjector Projector,
    IPrecomputedSuggestions Precomputed);
