using OntologyPlayground.Application.KnowledgeGraph;
using OntologyPlayground.Application.Ports;
using OntologyPlayground.Domain.Guided;
using OntologyPlayground.Domain.Ontology;
using OntologyPlayground.Domain.Schema;

namespace OntologyPlayground.Application.Querying;

/// <summary>What a world is built from.</summary>
/// <param name="Schema">The schema.</param>
/// <param name="State">The decisions.</param>
/// <param name="DatabasePath">The database.</param>
/// <param name="BaseIri">The ontology namespace.</param>
/// <param name="Notes">Walkthrough quality notes.</param>
public sealed record QueryWorldInput(SchemaModel Schema, GuidedSessionState State, string DatabasePath, string BaseIri, IReadOnlyList<QualityNote> Notes);

/// <summary>Builds the world a question is answered against from a schema and a set of decisions.</summary>
public static class QueryWorldBuilder
{
    /// <summary>Reads the enumeration values and builds the ontology the same way the guided flow stores it.</summary>
    /// <param name="guard">The SQL guard (enumeration values).</param>
    /// <param name="timeout">Guard timeout.</param>
    /// <param name="input">Schema, decisions, database, namespace and notes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The world.</returns>
    public static async Task<QueryWorld> BuildAsync(ISqlGuardedExecutor guard, TimeSpan timeout, QueryWorldInput input, CancellationToken cancellationToken)
    {
        var members = await EnumerationMemberReader.ReadAsync(guard, input.DatabasePath, input.Schema, input.State, timeout, cancellationToken);
        var ontology = OntologyBuilder.Build(input.Schema, input.State, input.BaseIri, members);
        return new QueryWorld(input.Schema, ontology, input.State, members, input.Notes, input.DatabasePath);
    }
}
