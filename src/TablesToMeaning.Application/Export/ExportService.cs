using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Interchange;
using TablesToMeaning.Domain.Mapping;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Shapes;

namespace TablesToMeaning.Application.Export;

/// <summary>What can be exported.</summary>
public enum ExportArtifact
{
    /// <summary>The OWL ontology.</summary>
    Ontology,

    /// <summary>The R2RML mapping (after step 3).</summary>
    Mapping,

    /// <summary>The SHACL shapes (after step 3).</summary>
    Shapes,

    /// <summary>The Apache Ossie semantic model, always YAML (after step 3). NVIDIA Auto Ontology imports it.</summary>
    Ossie,

    /// <summary>The Wren AI manifest (MDL), always JSON (after step 3).</summary>
    Wren,
}

/// <summary>An export request.</summary>
/// <param name="Artifact">What to export.</param>
/// <param name="Format">The RDF serialization; the semantic layers have one format each and ignore it.</param>
/// <param name="BaseIri">The namespace of the exported elements; null for the session's.</param>
/// <param name="Provenance">Keep the provenance annotations (ontology only).</param>
public sealed record ExportRequest(ExportArtifact Artifact, RdfFormat Format, string? BaseIri, bool Provenance);

/// <summary>An exported file.</summary>
/// <param name="FileName">Suggested file name.</param>
/// <param name="ContentType">Media type.</param>
/// <param name="Content">The document.</param>
public sealed record ExportFile(string FileName, string ContentType, string Content);

/// <summary>
/// Exports a session's ontology, mapping or shapes, built again from its decisions under the chosen base IRI, in
/// Turtle, RDF/XML or JSON-LD; or the semantic model other tools read (Apache Ossie, Wren AI).
/// </summary>
public sealed class ExportService(
    ISessionStore store,
    IRdfExporter exporter,
    IMappingGenerator mappings,
    IShapeGenerator shapes,
    ISemanticModelWriter semanticModels,
    GuidedDataAccess access,
    PipelineSettings settings)
{
    private static readonly Dictionary<RdfFormat, (string Extension, string ContentType)> Formats = new()
    {
        [RdfFormat.Turtle] = ("ttl", "text/turtle"),
        [RdfFormat.RdfXml] = ("rdf", "application/rdf+xml"),
        [RdfFormat.JsonLd] = ("jsonld", "application/ld+json"),
    };

    /// <summary>Exports a file.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="request">What and how.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The file, or a failure.</returns>
    public async Task<GuidedResult<ExportFile>> ExportAsync(SessionId sessionId, ExportRequest request, CancellationToken cancellationToken)
    {
        var (failure, workspace, schema, state) = await LoadAsync(sessionId, request, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        var members = await EnumerationMemberReader.ReadAsync(access.Guard, workspace!.DatabasePath, schema!.Schema, state!, access.GuardSettings.Timeout, cancellationToken);
        var ontology = OntologyBuilder.Build(schema.Schema, state!, request.BaseIri ?? settings.NamespaceFor(workspace.SampleId ?? sessionId.Value), members);
        var source = workspace.SampleId ?? "database";
        var content = request.Artifact switch
        {
            ExportArtifact.Ossie => semanticModels.ToOssieYaml(OssieBuilder.Build(schema.Schema, schema.Profiles, state!, ontology, source)),
            ExportArtifact.Wren => semanticModels.ToMdlJson(MdlBuilder.Build(schema.Schema, state!, ontology, source)),
            ExportArtifact.Mapping => exporter.Convert(mappings.ToTurtle(MappingBuilder.Build(schema.Schema, state!, ontology)), request.Format),
            ExportArtifact.Shapes => exporter.Convert(shapes.ToTurtle(ShapeBuilder.Build(schema.Schema, schema.Profiles, ontology)), request.Format),
            _ => exporter.Ontology(ontology, request.Format, request.Provenance),
        };
        var (extension, contentType) = FileOf(request);
        var name = $"{source}-{request.Artifact.ToString().ToLowerInvariant()}.{extension}";
        return GuidedResult.Success(new ExportFile(name, contentType, content));
    }

    private static (string Extension, string ContentType) FileOf(ExportRequest request) => request.Artifact switch
    {
        ExportArtifact.Ossie => ("yaml", "application/yaml"),
        ExportArtifact.Wren => ("json", "application/json"),
        _ => Formats[request.Format],
    };

    /// <summary>The session, its schema and decisions, or why the export is not possible.</summary>
    private async Task<(GuidedResult<ExportFile>? Failure, SessionWorkspace? Workspace, SessionSchema? Schema, GuidedSessionState? State)> LoadAsync(
        SessionId sessionId, ExportRequest request, CancellationToken cancellationToken)
    {
        var workspace = await store.FindAsync(sessionId, cancellationToken);
        if (workspace is null)
        {
            return (GuidedResult.Failure<ExportFile>(GuidedOutcome.SessionNotFound), null, null, null);
        }

        var schema = workspace.Status == SessionStatus.Completed ? await store.ReadArtifactAsync<SessionSchema>(sessionId, SessionArtifact.Schema, cancellationToken) : null;
        if (schema is null)
        {
            return (GuidedResult.Failure<ExportFile>(GuidedOutcome.NotReady), null, null, null);
        }

        if (request.BaseIri is { } baseIri && !IsBaseIri(baseIri))
        {
            return (GuidedResult.Failure<ExportFile>(GuidedOutcome.InvalidAnswer, "Enter an absolute http or https IRI that ends with / or #."), null, null, null);
        }

        var state = await store.ReadArtifactAsync<GuidedSessionState>(sessionId, SessionArtifact.Guided, cancellationToken) ?? GuidedSessionState.Start();
        return request.Artifact != ExportArtifact.Ontology && !state.IsCompleted(GuidedStepKind.DefineRelationships)
            ? (GuidedResult.Failure<ExportFile>(GuidedOutcome.StepNotAvailable, "This export is available once step 3 is completed."), null, null, null)
            : (null, workspace, schema, state);
    }

    /// <summary>An absolute http(s) IRI ending with a slash or a hash.</summary>
    /// <param name="value">The candidate.</param>
    /// <returns><see langword="true"/> when it can be a namespace.</returns>
    public static bool IsBaseIri(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && (value.EndsWith('/') || value.EndsWith('#'))
        && !value.Any(char.IsWhiteSpace);
}
