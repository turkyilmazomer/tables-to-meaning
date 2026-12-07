using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Mapping;
using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Application.UseCases;

/// <summary>Messages shared by the knowledge graph use cases.</summary>
internal static class KnowledgeGraphMessages
{
    public const string NotBuilt = "The knowledge graph is not built yet; it is built once step 3 is completed.";
}

/// <summary>Reports where the knowledge graph build stands.</summary>
public sealed class GetKnowledgeGraph(ISessionStore store, KnowledgeGraphSettings settings)
{
    /// <summary>Reads the status.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The status (queued once step 3 is completed and no build result exists yet).</returns>
    public async Task<GuidedResult<KnowledgeGraphState>> ExecuteAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        if (await store.FindAsync(sessionId, cancellationToken) is null)
        {
            return GuidedResult.Failure<KnowledgeGraphState>(GuidedOutcome.SessionNotFound);
        }

        if (await store.ReadArtifactAsync<KnowledgeGraphState>(sessionId, SessionArtifact.KnowledgeGraph, cancellationToken) is { } state)
        {
            return GuidedResult.Success(state);
        }

        var guided = await store.ReadArtifactAsync<GuidedSessionState>(sessionId, SessionArtifact.Guided, cancellationToken);
        var notStarted = KnowledgeGraphState.NotStarted(settings.MaxTriples);
        return GuidedResult.Success(guided?.IsCompleted(GuidedStepKind.DefineRelationships) == true ? notStarted with { Status = KnowledgeGraphStatus.Queued } : notStarted);
    }
}

/// <summary>Returns the quality panel, with the walkthrough's notes on columns (Explore path).</summary>
public sealed class GetQualityReport(ISessionStore store, IWalkthroughRepository walkthroughs)
{
    /// <summary>Reads the report.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The report, or not ready before the knowledge graph is built.</returns>
    public async Task<GuidedResult<QualityReport>> ExecuteAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        var workspace = await store.FindAsync(sessionId, cancellationToken);
        if (workspace is null)
        {
            return GuidedResult.Failure<QualityReport>(GuidedOutcome.SessionNotFound);
        }

        var report = await store.ReadArtifactAsync<QualityReport>(sessionId, SessionArtifact.Quality, cancellationToken);
        if (report is null)
        {
            return GuidedResult.Failure<QualityReport>(GuidedOutcome.NotReady, KnowledgeGraphMessages.NotBuilt);
        }

        var notes = (workspace.SampleId is null ? null : walkthroughs.Find(workspace.SampleId))?.QualityNotes ?? [];
        return GuidedResult.Success(report with
        {
            Groups = [.. report.Groups.Select(group => group with
            {
                Note = notes.FirstOrDefault(note => group.Column is not null && string.Equals(note.TargetId, $"{group.Table}.{group.Column}", StringComparison.OrdinalIgnoreCase))?.Explanation,
            })],
        });
    }
}

/// <summary>Individuals of one class and the relationships among them, asserted and inferred.</summary>
public sealed class GetInstances(ISessionStore store)
{
    /// <summary>Reads the class's instances.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="classId">The class local name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The instances; an empty graph when the class has none.</returns>
    public async Task<GuidedResult<InstanceGraph>> ExecuteAsync(SessionId sessionId, string classId, CancellationToken cancellationToken)
    {
        if (await store.FindAsync(sessionId, cancellationToken) is null)
        {
            return GuidedResult.Failure<InstanceGraph>(GuidedOutcome.SessionNotFound);
        }

        var index = await store.ReadArtifactAsync<InstanceIndex>(sessionId, SessionArtifact.Instances, cancellationToken);
        if (index is null)
        {
            return GuidedResult.Failure<InstanceGraph>(GuidedOutcome.NotReady, KnowledgeGraphMessages.NotBuilt);
        }

        return GuidedResult.Success(index.Classes.FirstOrDefault(graph => graph.ClassId == classId) ?? new InstanceGraph(classId, 0, [], []));
    }
}

/// <summary>Where an asserted premise comes from in the database.</summary>
/// <param name="Table">Table.</param>
/// <param name="Key">Row key.</param>
/// <param name="Column">Column (or foreign key columns).</param>
public sealed record PremiseSource(string Table, string Key, string? Column);

/// <summary>The guided decision an ontology premise comes from.</summary>
/// <param name="Step">The step.</param>
/// <param name="TargetId">The item.</param>
public sealed record DecisionReference(GuidedStepKind Step, string TargetId);

/// <summary>A premise with where it comes from.</summary>
/// <param name="Premise">The premise.</param>
/// <param name="Source">Database row and column (asserted premises).</param>
/// <param name="Decision">Guided decision (ontology premises).</param>
public sealed record WhyPremise(TriplePremise Premise, PremiseSource? Source, DecisionReference? Decision);

/// <summary>The explanation of an inferred triple.</summary>
/// <param name="Inference">The inferred triple, its rule and parameters.</param>
/// <param name="Premises">Its premises with their origins.</param>
/// <param name="Labels">Readable labels for every IRI involved.</param>
/// <param name="RuleDefinition">The rule's readable SPARQL definition.</param>
public sealed record WhyView(InferredTriple Inference, IReadOnlyList<WhyPremise> Premises, IReadOnlyDictionary<string, string> Labels, string? RuleDefinition = null);

/// <summary>Explains an inferred triple: the rule, its parameters and each premise with where it comes from.</summary>
public sealed class ExplainInference(ISessionStore store, IRuleCatalog rules)
{
    /// <summary>Explains a triple.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="tripleId">The inferred triple's identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The explanation; item not found when the triple was not inferred.</returns>
    public async Task<GuidedResult<WhyView>> ExecuteAsync(SessionId sessionId, string tripleId, CancellationToken cancellationToken)
    {
        if (await store.FindAsync(sessionId, cancellationToken) is null)
        {
            return GuidedResult.Failure<WhyView>(GuidedOutcome.SessionNotFound);
        }

        var inferences = await store.ReadArtifactAsync<IReadOnlyList<InferredTriple>>(sessionId, SessionArtifact.Inferences, cancellationToken);
        var ontology = await store.ReadArtifactAsync<OntologyModel>(sessionId, SessionArtifact.Ontology, cancellationToken);
        var schema = await store.ReadArtifactAsync<SessionSchema>(sessionId, SessionArtifact.Schema, cancellationToken);
        if (inferences is null || ontology is null || schema is null)
        {
            return GuidedResult.Failure<WhyView>(GuidedOutcome.NotReady, KnowledgeGraphMessages.NotBuilt);
        }

        var inference = inferences.FirstOrDefault(candidate => candidate.Id == tripleId);
        if (inference is null)
        {
            return GuidedResult.Failure<WhyView>(GuidedOutcome.ItemNotFound, "No inferred triple has this id.");
        }

        var instances = await store.ReadArtifactAsync<InstanceIndex>(sessionId, SessionArtifact.Instances, cancellationToken);
        var explainer = new Explainer(ontology, schema, instances);
        var premises = inference.Premises.Select(explainer.Explain).ToList();
        return GuidedResult.Success(new WhyView(inference, premises, explainer.Labels(inference), rules.Definition(inference.RuleId)));
    }

    /// <summary>Traces premises to rows and decisions and labels IRIs.</summary>
    private sealed class Explainer(OntologyModel ontology, SessionSchema schema, InstanceIndex? instances)
    {
        private readonly string _dataNamespace = DataIris.DataNamespace(ontology.BaseIri);
        private readonly Dictionary<string, string> _nodeLabels = (instances?.Classes ?? [])
            .SelectMany(graph => graph.Nodes)
            .GroupBy(node => node.Iri, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Label, StringComparer.Ordinal);

        private readonly Dictionary<string, string> _termLabels = TermLabels(ontology);

        public WhyPremise Explain(TriplePremise premise) => premise.Origin switch
        {
            TripleOrigin.Asserted => new WhyPremise(premise, SourceOf(premise.Triple), null),
            TripleOrigin.Ontology => new WhyPremise(premise, null, DecisionOf(premise.Triple.Subject)),
            _ => new WhyPremise(premise, null, null),
        };

        public Dictionary<string, string> Labels(InferredTriple inference)
        {
            var iris = inference.Premises.Select(premise => premise.Triple).Append(inference.Triple)
                .SelectMany(triple => triple.Value.IsIri ? new[] { triple.Subject, triple.Predicate, triple.Value.Value } : [triple.Subject, triple.Predicate])
                .Concat(inference.Parameters.Values)
                .Distinct(StringComparer.Ordinal);
            return iris.ToDictionary(iri => iri, LabelOf, StringComparer.Ordinal);
        }

        private string LabelOf(string iri)
        {
            if (_nodeLabels.TryGetValue(iri, out var label))
            {
                return label;
            }

            if (Individual(iri) is { } individual)
            {
                return $"{individual.Class.Label} {individual.Key}";
            }

            return _termLabels.GetValueOrDefault(iri, iri);
        }

        /// <summary>Labels of classes, value classes, properties and inverses, by IRI.</summary>
        private static Dictionary<string, string> TermLabels(OntologyModel ontology)
        {
            var labels = new Dictionary<string, string>(StringComparer.Ordinal);
            void Add(string? local, string? label)
            {
                if (local is not null && label is not null)
                {
                    labels.TryAdd(ontology.BaseIri + local, label);
                }
            }

            ontology.Classes.ToList().ForEach(ontClass => Add(ontClass.Id, ontClass.Label));
            (ontology.ValueClasses ?? []).ToList().ForEach(valueClass => Add(valueClass.Id, valueClass.Label));
            ontology.ObjectProperties.ToList().ForEach(property =>
            {
                Add(property.Id, property.Label);
                Add(property.InverseId, property.InverseName);
            });
            ontology.DataProperties.ToList().ForEach(property => Add(property.Id, property.Label));
            return labels;
        }

        private PremiseSource? SourceOf(GraphTriple triple)
        {
            if (Individual(triple.Subject) is not { } individual)
            {
                return null;
            }

            var local = triple.Predicate.StartsWith(ontology.BaseIri, StringComparison.Ordinal) ? triple.Predicate[ontology.BaseIri.Length..] : string.Empty;
            var column = ontology.DataProperties.FirstOrDefault(property => property.Id == local)?.SourceColumn
                ?? ForeignKeyColumns(ontology.ObjectProperties.FirstOrDefault(property => property.Id == local));
            return new PremiseSource(individual.Class.SourceTable, individual.Key, column);
        }

        private string? ForeignKeyColumns(OntObjectProperty? property)
        {
            var foreignKey = property is null ? null : schema.Schema.ForeignKeys.FirstOrDefault(candidate => candidate.Id == property.SourceForeignKeyId);
            return foreignKey is null ? null : string.Join(", ", foreignKey.FromColumns);
        }

        private (OntClass Class, string Key)? Individual(string iri)
        {
            if (!iri.StartsWith(_dataNamespace, StringComparison.Ordinal))
            {
                return null;
            }

            var rest = iri[_dataNamespace.Length..];
            var slash = rest.IndexOf('/', StringComparison.Ordinal);
            var ontClass = slash < 0 ? null : ontology.Classes.FirstOrDefault(candidate => candidate.Id == rest[..slash]);
            return ontClass is null ? null : (ontClass, Uri.UnescapeDataString(rest[(slash + 1)..]));
        }

        /// <summary>The step 3 decision behind an ontology term (a property, its inverse or chain, or a value class).</summary>
        private DecisionReference? DecisionOf(string iri)
        {
            var local = iri.StartsWith(ontology.BaseIri, StringComparison.Ordinal) ? iri[ontology.BaseIri.Length..] : null;
            var property = ontology.ObjectProperties.FirstOrDefault(candidate => candidate.Id == local || candidate.InverseId == local)
                ?? ontology.ValueClasses?.Where(valueClass => valueClass.Id == local).Select(valueClass => ontology.ObjectProperties.FirstOrDefault(candidate => candidate.Id == valueClass.PropertyId)).FirstOrDefault();
            if (property is null)
            {
                return null;
            }

            if (property.Source == ObjectPropertySource.LinkTable)
            {
                return new DecisionReference(GuidedStepKind.DefineRelationships, property.SourceForeignKeyId);
            }

            var foreignKey = schema.Schema.ForeignKeys.FirstOrDefault(candidate => candidate.Id == property.SourceForeignKeyId);
            return foreignKey is null ? null : new DecisionReference(GuidedStepKind.DefineRelationships, GuidedItemCatalog.ForeignKeyTarget(foreignKey));
        }
    }
}

/// <summary>Returns a knowledge graph artifact as text (Turtle), by name.</summary>
public sealed class GetKnowledgeGraphArtifact(ISessionStore store)
{
    /// <summary>The artifacts that can be read, by file name.</summary>
    public static readonly IReadOnlyDictionary<string, SessionArtifact> Artifacts = new Dictionary<string, SessionArtifact>(StringComparer.Ordinal)
    {
        ["ontology.ttl"] = SessionArtifact.OntologyTurtle,
        ["mapping.ttl"] = SessionArtifact.Mapping,
        ["shapes.ttl"] = SessionArtifact.Shapes,
        ["quality-report.ttl"] = SessionArtifact.QualityTurtle,
    };

    /// <summary>Reads an artifact.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="name">The file name (see <see cref="Artifacts"/>).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The text; item not found for unknown names; not ready before it exists.</returns>
    public async Task<GuidedResult<string>> ExecuteAsync(SessionId sessionId, string name, CancellationToken cancellationToken)
    {
        if (await store.FindAsync(sessionId, cancellationToken) is null)
        {
            return GuidedResult.Failure<string>(GuidedOutcome.SessionNotFound);
        }

        if (!Artifacts.TryGetValue(name, out var artifact))
        {
            return GuidedResult.Failure<string>(GuidedOutcome.ItemNotFound, "Unknown artifact.");
        }

        var text = await store.ReadTextArtifactAsync(sessionId, artifact, cancellationToken);
        return text is null ? GuidedResult.Failure<string>(GuidedOutcome.NotReady, "This artifact has not been produced yet.") : GuidedResult.Success(text);
    }
}
