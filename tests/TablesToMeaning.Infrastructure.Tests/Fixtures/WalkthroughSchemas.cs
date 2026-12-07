using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Infrastructure.Sqlite;

namespace TablesToMeaning.Infrastructure.Tests.Fixtures;

/// <summary>
/// The schema a sample's walkthrough assumes. Chinook and Northwind declare every foreign key. Aero declares none: its
/// walkthrough assumes the rule-inferred references plus the three AI-proposed references confirmed by value coverage
/// (what the Explore path has once the precomputed suggestions are loaded).
/// </summary>
public static class WalkthroughSchemas
{
    private const double ProposalConfidence = 0.9;

    private static readonly ReferenceCandidate[] AeroProposals =
    [
        Proposal("FLT", "DEP_STN"),
        Proposal("FLT", "ARR_STN"),
        Proposal("CRW_MBR", "BASE_STN"),
    ];

    public static async Task<SchemaModel> ReadAsync(string sampleId, CancellationToken cancellationToken)
    {
        var database = SampleDatabases.Ingested(sampleId);
        var schema = await new SqliteSchemaReader().ReadAsync(database, cancellationToken);
        if (sampleId != SampleDatabases.Aero)
        {
            return schema;
        }

        var inferrer = new NameAndCoverageForeignKeyInferrer();
        var withInferred = schema.WithForeignKeys(await inferrer.InferAsync(database, schema, cancellationToken));
        return withInferred.WithForeignKeys(await inferrer.ValidateCandidatesAsync(database, withInferred, AeroProposals, cancellationToken));
    }

    private static ReferenceCandidate Proposal(string table, string column) =>
        new(table, column, "STN", "STN_CD", ProposalConfidence, "Airport codes.", "walkthrough-fixture");
}
