using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Application.UseCases;

/// <summary>Reads a session's ontology model.</summary>
public sealed class GetSessionOntology(ISessionStore store)
{
    /// <summary>Reads the ontology.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The ontology, or a status explaining why it is unavailable.</returns>
    public Task<SessionQueryResult<OntologyModel>> ExecuteAsync(SessionId sessionId, CancellationToken cancellationToken) =>
        SessionArtifactReader.ReadAsync<OntologyModel>(store, sessionId, SessionArtifact.Ontology, cancellationToken);
}
