using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Domain.Suggestions;

namespace TablesToMeaning.Application.Tests.Fakes;

/// <summary>Configurable stand-ins for the pipeline's data ports.</summary>
internal sealed class StubAdapters : IDatabaseIngestor, ISchemaReader, IProfiler, IForeignKeyInferrer, IOntologyProjector, IPrecomputedSuggestions
{
    public static readonly SchemaModel Schema = new(
        [
            new TableInfo("Artist", [new ColumnInfo("ArtistId", "INTEGER", false, 1, true)], 3),
            new TableInfo("Album", [new ColumnInfo("AlbumId", "INTEGER", false, 1, true), new ColumnInfo("ArtistId", "INTEGER", true, 0, false)], 5),
        ],
        []);

    public static readonly ForeignKeyInfo InferredAlbumArtist = new(
        "Album.ArtistId->Artist.ArtistId",
        "Album",
        ["ArtistId"],
        "Artist",
        ["ArtistId"],
        new Provenance(ProvenanceKind.Inferred, 1, [new Evidence("value-coverage", "100%", 1)], null));

    public Exception? IngestFailure { get; init; }

    public Exception? ProfileFailure { get; init; }

    public LlmSuggestionSet? Precomputed { get; init; }

    public PipelineAdapters AsAdapters() => new(this, this, this, this, this, this);

    public Task<LlmSuggestionSet?> FindAsync(string sampleId, LlmDataPolicy policy, CancellationToken cancellationToken) => Task.FromResult(Precomputed);

    public Task<IngestedDatabase> IngestAsync(string databasePath, CancellationToken cancellationToken) =>
        IngestFailure is null ? Task.FromResult(new IngestedDatabase(databasePath, 1024, 2)) : Task.FromException<IngestedDatabase>(IngestFailure);

    public Task<SchemaModel> ReadAsync(IngestedDatabase database, CancellationToken cancellationToken) => Task.FromResult(Schema);

    public Task<IReadOnlyList<TableProfile>> ProfileAsync(IngestedDatabase database, SchemaModel schema, CancellationToken cancellationToken) =>
        ProfileFailure is null
            ? Task.FromResult<IReadOnlyList<TableProfile>>([.. schema.Tables.Select(table => new TableProfile(table.Name, table.RowCount, []))])
            : Task.FromException<IReadOnlyList<TableProfile>>(ProfileFailure);

    public Task<IReadOnlyList<ForeignKeyInfo>> InferAsync(IngestedDatabase database, SchemaModel schema, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ForeignKeyInfo>>([InferredAlbumArtist]);

    public IReadOnlyList<ReferenceCandidate> ValidatedCandidates { get; private set; } = [];

    public Task<IReadOnlyList<ForeignKeyInfo>> ValidateCandidatesAsync(IngestedDatabase database, SchemaModel schema, IReadOnlyList<ReferenceCandidate> candidates, CancellationToken cancellationToken)
    {
        ValidatedCandidates = candidates;
        return Task.FromResult<IReadOnlyList<ForeignKeyInfo>>(
            [.. candidates.Select(candidate => new ForeignKeyInfo(
                ForeignKeyInfo.CreateId(candidate.FromTable, [candidate.FromColumn], candidate.ToTable, [candidate.ToColumn]),
                candidate.FromTable,
                [candidate.FromColumn],
                candidate.ToTable,
                [candidate.ToColumn],
                new Provenance(ProvenanceKind.Inferred, 1, [new Evidence("llm-proposed", candidate.Rationale)], null)))]);
    }

    public string ToTurtle(OntologyModel ontology) => $"# {ontology.Classes.Count} classes";
}
