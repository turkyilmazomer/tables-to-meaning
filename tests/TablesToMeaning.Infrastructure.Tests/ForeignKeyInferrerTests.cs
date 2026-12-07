using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain;
using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Infrastructure.Sqlite;
using TablesToMeaning.Infrastructure.Tests.Fixtures;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class ForeignKeyInferrerTests
{
    [Fact]
    public async Task Infers_exactly_the_expected_foreign_keys_from_names_and_value_coverage()
    {
        var inferred = await InferAsync();

        inferred.Select(foreignKey => foreignKey.Id).Order(StringComparer.Ordinal).ShouldBe(
        [
            "OrderLine.OrderId->orders.id",
            "OrderLine.ProductId->Product.ProductId",
            "orders.customer_id->customers.id",
            "staff.reports_to->staff.id",
        ]);
        inferred.ShouldAllBe(foreignKey => foreignKey.Provenance.Kind == ProvenanceKind.Inferred);
    }

    [Fact]
    public async Task Records_name_and_coverage_evidence()
    {
        var inferred = await InferAsync();

        var customer = inferred.Single(foreignKey => foreignKey.Id == "orders.customer_id->customers.id");
        customer.Provenance.Confidence.ShouldBe(1.0);
        customer.Provenance.Evidence.Select(evidence => evidence.Kind).ShouldBe(["table-name-plus-suffix", "value-coverage"]);
        customer.Provenance.Evidence[1].Description.ShouldContain("38 of 38 non-null values");

        var product = inferred.Single(foreignKey => foreignKey.Id == "OrderLine.ProductId->Product.ProductId");
        product.Provenance.Evidence[0].Kind.ShouldBe("same-key-name");
    }

    [Theory]
    [InlineData("region_id")]
    [InlineData("legacy_ref")]
    public async Task Does_not_infer_low_coverage_or_unmatched_names(string column)
    {
        var inferred = await InferAsync();

        inferred.ShouldNotContain(foreignKey => foreignKey.FromTable == "orders" && foreignKey.FromColumns.Contains(column));
    }

    [Fact]
    public async Task Infers_a_self_reference_from_a_hierarchy_hint_but_not_one_with_low_coverage()
    {
        var inferred = await InferAsync();

        var reportsTo = inferred.Single(foreignKey => foreignKey.Id == "staff.reports_to->staff.id");
        reportsTo.Provenance.Evidence.Select(evidence => evidence.Kind).ShouldBe(["self-reference-hint", "value-coverage"]);
        reportsTo.Provenance.Evidence[0].Description.ShouldContain("'reportsto'");
        inferred.ShouldNotContain(foreignKey => foreignKey.FromColumns.Contains("mentor_id"));
    }

    [Fact]
    public async Task Does_not_repeat_declared_foreign_keys()
    {
        var inferred = await InferAsync();

        inferred.ShouldNotContain(foreignKey => foreignKey.FromTable == "shipments");
    }

    [Theory]
    [MemberData(nameof(SampleDatabases.WithDeclaredForeignKeys), MemberType = typeof(SampleDatabases))]
    public async Task Infers_nothing_new_when_all_foreign_keys_are_declared(string sampleId)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var database = SampleDatabases.Ingested(sampleId);
        var schema = await new SqliteSchemaReader().ReadAsync(database, cancellationToken);

        var inferred = await new NameAndCoverageForeignKeyInferrer().InferAsync(database, schema, cancellationToken);

        inferred.ShouldBeEmpty();
    }

    [Fact]
    public async Task Aero_rules_find_the_name_matches_and_the_supervisor_self_reference_but_not_the_station_codes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var database = SampleDatabases.Ingested(SampleDatabases.Aero);
        var schema = await new SqliteSchemaReader().ReadAsync(database, cancellationToken);

        var inferred = await new NameAndCoverageForeignKeyInferrer().InferAsync(database, schema, cancellationToken);

        inferred.Select(foreignKey => foreignKey.Id).Order(StringComparer.Ordinal).ShouldBe(
        [
            "ACT.ARL_CD->ARL.ARL_CD",
            "ACT.STS_CD->ACT_STS.STS_CD",
            "ACT.TYP_CD->ACT_TYP.TYP_CD",
            "CRW_ASG.EMP_NO->CRW_MBR.EMP_NO",
            "CRW_ASG.LEG_ID->FLT_LEG.LEG_ID",
            "CRW_MBR.ARL_CD->ARL.ARL_CD",
            "CRW_MBR.RNK_CD->RNK.RNK_CD",
            "CRW_MBR.SUPV_EMP->CRW_MBR.EMP_NO",
            "FLT.ARL_CD->ARL.ARL_CD",
            "FLT_LEG.ACT_REG->ACT.ACT_REG",
            "FLT_LEG.FLT_NO->FLT.FLT_NO",
        ]);
    }

    [Fact]
    public async Task Accepts_proposed_references_only_when_value_coverage_confirms_them()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var database = SampleDatabases.Ingested(SampleDatabases.Aero);
        var schema = await new SqliteSchemaReader().ReadAsync(database, cancellationToken);
        ReferenceCandidate[] candidates =
        [
            Candidate("FLT", "DEP_STN", "STN", "STN_CD"),
            Candidate("FLT", "ARR_STN", "STN", "STN_CD"),
            Candidate("CRW_MBR", "BASE_STN", "STN", "STN_CD"),
            Candidate("FLT", "DEP_STN", "STN", "STN_CD"),
            Candidate("FLT_LEG", "DLY_CD", "STN", "STN_CD"),
            Candidate("STN", "TZ_OFS", "ARL", "ARL_CD"),
            Candidate("ACT", "NO_SUCH_COLUMN", "STN", "STN_CD"),
            Candidate("ACT", "TYP_CD", "STN", "CTY_NM"),
        ];

        var accepted = await new NameAndCoverageForeignKeyInferrer().ValidateCandidatesAsync(database, schema, candidates, cancellationToken);

        accepted.Select(foreignKey => foreignKey.Id).ShouldBe(
        [
            "FLT.DEP_STN->STN.STN_CD",
            "FLT.ARR_STN->STN.STN_CD",
            "CRW_MBR.BASE_STN->STN.STN_CD",
        ]);
        var departure = accepted[0];
        departure.Provenance.Kind.ShouldBe(ProvenanceKind.Inferred);
        departure.Provenance.Evidence.Select(evidence => evidence.Kind).ShouldBe(["llm-proposed", "value-coverage"]);
        departure.Provenance.Evidence[0].Description.ShouldContain("test-model");
        departure.Provenance.Evidence[0].Description.ShouldContain("0.90");
    }

    [Fact]
    public async Task Rejects_proposals_for_columns_that_already_reference_something()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var database = await TestDatabase.CreateAsync("no-foreign-keys.sql", cancellationToken);
        var schema = await new SqliteSchemaReader().ReadAsync(database.AsIngested(), cancellationToken);

        var accepted = await new NameAndCoverageForeignKeyInferrer().ValidateCandidatesAsync(
            database.AsIngested(),
            schema,
            [Candidate("shipments", "order_id", "orders", "id"), Candidate("orders", "legacy_ref", "customers", "id"), Candidate("staff", "mentor_id", "staff", "id")],
            cancellationToken);

        accepted.Select(foreignKey => foreignKey.Id).ShouldBe(["orders.legacy_ref->customers.id"]);
    }

    private static ReferenceCandidate Candidate(string fromTable, string fromColumn, string toTable, string toColumn) =>
        new(fromTable, fromColumn, toTable, toColumn, 0.9, "Looks like a code of the target.", "test-model");

    private static async Task<IReadOnlyList<ForeignKeyInfo>> InferAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var database = await TestDatabase.CreateAsync("no-foreign-keys.sql", cancellationToken);
        var schema = await new SqliteSchemaReader().ReadAsync(database.AsIngested(), cancellationToken);
        return await new NameAndCoverageForeignKeyInferrer().InferAsync(database.AsIngested(), schema, cancellationToken);
    }
}
