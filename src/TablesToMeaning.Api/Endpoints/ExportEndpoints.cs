using System.Text;
using TablesToMeaning.Application.Export;
using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Api.Endpoints;

/// <summary>Export of the ontology, the R2RML mapping, the SHACL shapes and the semantic models for other tools.</summary>
public static class ExportEndpoints
{
    /// <summary>Maps <c>GET /api/sessions/{sessionId}/export</c>.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The same route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapExportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"{ApiFallbackEndpoints.ApiPrefix}/sessions/{{sessionId}}/export", ExportAsync);
        return endpoints;
    }

    private static async Task<IResult> ExportAsync(
        string sessionId,
        string? artifact,
        string? format,
        string? baseIri,
        bool? provenance,
        ExportService export,
        CancellationToken cancellationToken)
    {
        if (!SessionId.TryParse(sessionId, out var id))
        {
            return GuidedResults.SessionNotFound();
        }

        if (!TryParse(artifact, ExportArtifact.Ontology, out ExportArtifact kind) || !TryParse(format, RdfFormat.Turtle, out RdfFormat rdfFormat))
        {
            return TypedResults.Problem(title: "Use artifact=ontology|mapping|shapes|ossie|wren and format=turtle|rdfXml|jsonLd.", statusCode: StatusCodes.Status400BadRequest);
        }

        var result = await export.ExportAsync(id, new ExportRequest(kind, rdfFormat, string.IsNullOrWhiteSpace(baseIri) ? null : baseIri.Trim(), provenance ?? true), cancellationToken);
        return result is { Outcome: GuidedOutcome.Ok, Value: { } file }
            ? TypedResults.File(Encoding.UTF8.GetBytes(file.Content), file.ContentType + "; charset=utf-8", file.FileName)
            : GuidedResults.From(result, value => value);
    }

    private static bool TryParse<T>(string? value, T fallback, out T parsed)
        where T : struct, Enum
    {
        parsed = fallback;
        return string.IsNullOrWhiteSpace(value) || (Enum.TryParse(value, ignoreCase: true, out parsed) && Enum.IsDefined(parsed));
    }
}
