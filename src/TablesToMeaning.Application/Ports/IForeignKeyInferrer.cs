using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Application.Ports;

/// <summary>Finds foreign keys that are not declared in the schema.</summary>
public interface IForeignKeyInferrer
{
    /// <summary>Infers undeclared foreign keys.</summary>
    /// <param name="database">The validated database.</param>
    /// <param name="schema">Its schema with declared foreign keys.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>New foreign keys with <c>Inferred</c> provenance and evidence; never duplicates of declared ones.</returns>
    Task<IReadOnlyList<ForeignKeyInfo>> InferAsync(IngestedDatabase database, SchemaModel schema, CancellationToken cancellationToken);

    /// <summary>
    /// Checks references proposed by a language model: a candidate becomes an inferred foreign key only when at least
    /// 95% of its non-null values exist in the target column (self-references must also not be trivial).
    /// </summary>
    /// <param name="database">The validated database.</param>
    /// <param name="schema">The schema with declared and already inferred foreign keys.</param>
    /// <param name="candidates">Proposed references.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The accepted candidates as inferred foreign keys, with the proposal and the coverage as evidence.</returns>
    Task<IReadOnlyList<ForeignKeyInfo>> ValidateCandidatesAsync(
        IngestedDatabase database,
        SchemaModel schema,
        IReadOnlyList<ReferenceCandidate> candidates,
        CancellationToken cancellationToken);
}
