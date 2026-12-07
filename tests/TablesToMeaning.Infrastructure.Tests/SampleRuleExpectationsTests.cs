using TablesToMeaning.Application.Guided;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Infrastructure.Sqlite;
using TablesToMeaning.Infrastructure.Tests.Fixtures;

namespace TablesToMeaning.Infrastructure.Tests;

/// <summary>The rule tables from the M2 plan, checked against the real sample schemas.</summary>
public sealed class SampleRuleExpectationsTests
{
    private readonly DeterministicSuggestionEngine _engine = new();

    [Theory]
    [InlineData("chinook", "PlaylistTrack", "Genre,MediaType")]
    [InlineData("northwind", "CustomerCustomerDemo,EmployeeTerritories", "Regions")]
    public async Task Step_one_classifies_link_tables_enumerations_and_concepts(string sampleId, string linkTables, string enumerations)
    {
        var schema = await ReadAsync(sampleId);

        var roles = GuidedItemCatalog.ItemsFor(GuidedStepKind.ClassifyTables, schema, GuidedSessionState.Start())
            .ToDictionary(item => item.TargetId, item => Suggest(schema, GuidedStepKind.ClassifyTables, item).ProposedValue.Role);

        roles.Where(role => role.Value == TableRole.LinkTable).Select(role => role.Key).ShouldBe(linkTables.Split(','), ignoreOrder: true);
        roles.Where(role => role.Value == TableRole.Enumeration).Select(role => role.Key).ShouldBe(enumerations.Split(','), ignoreOrder: true);
    }

    [Theory]
    [InlineData("chinook", "Playlist", "C3")]
    [InlineData("chinook", "Artist", "C3")]
    [InlineData("chinook", "InvoiceLine", "C3")]
    [InlineData("northwind", "Order Details", "C3")]
    [InlineData("northwind", "Shippers", "C3")]
    [InlineData("northwind", "CustomerDemographics", "C3")]
    [InlineData("northwind", "Territories", "C3")]
    public async Task Borderline_tables_stay_concepts_for_the_documented_reason(string sampleId, string table, string rule)
    {
        var schema = await ReadAsync(sampleId);
        var item = GuidedItemCatalog.ItemsFor(GuidedStepKind.ClassifyTables, schema, GuidedSessionState.Start()).Single(candidate => candidate.TargetId == table);

        Suggest(schema, GuidedStepKind.ClassifyTables, item).Rule.ShouldBe(rule);
    }

    [Theory]
    [InlineData("chinook", "Album,Artist,Customer,Employee,Genre,Invoice,Invoice Line,Media Type,Playlist,Track")]
    [InlineData("northwind", "Category,Customer Demographic,Customer,Employee,Order Detail,Order,Product,Region,Shipper,Supplier,Territory")]
    public async Task Step_two_labels_follow_the_naming_rules(string sampleId, string labels)
    {
        var schema = await ReadAsync(sampleId);
        var state = GuidedPaths.FollowSuggestions(schema);

        var items = GuidedItemCatalog.ItemsFor(GuidedStepKind.NameConcepts, schema, state);

        items.Select(item => Suggest(schema, GuidedStepKind.NameConcepts, item, state).ProposedValue.Name!.Label).ShouldBe(labels.Split(','));
    }

    [Theory]
    [InlineData("chinook", "Track.AlbumId", "hasAlbum", PropertyCharacteristic.Functional)]
    [InlineData("chinook", "Customer.SupportRepId", "hasSupportRep", PropertyCharacteristic.Functional)]
    [InlineData("chinook", "Employee.ReportsTo", "reportsTo", PropertyCharacteristic.Transitive)]
    [InlineData("northwind", "Orders.ShipVia", "shipVia", PropertyCharacteristic.Functional)]
    [InlineData("northwind", "Employees.ReportsTo", "reportsTo", PropertyCharacteristic.Transitive)]
    public async Task Step_three_names_and_characteristics_follow_the_relationship_rules(string sampleId, string target, string name, PropertyCharacteristic characteristic)
    {
        var schema = await ReadAsync(sampleId);
        var state = GuidedPaths.FollowSuggestions(schema);
        var item = GuidedItemCatalog.ItemsFor(GuidedStepKind.DefineRelationships, schema, state).Single(candidate => candidate.TargetId == target);

        var value = Suggest(schema, GuidedStepKind.DefineRelationships, item, state).ProposedValue.Relationship!;

        value.Name.ShouldBe(name);
        value.Characteristics.ShouldBe([characteristic]);
    }

    [Theory]
    [InlineData("chinook", "PlaylistTrack", "hasTrack")]
    [InlineData("northwind", "EmployeeTerritories", "hasTerritory")]
    [InlineData("northwind", "CustomerCustomerDemo", "hasCustomerDemographic")]
    public async Task Link_tables_become_many_to_many_relationships(string sampleId, string table, string name)
    {
        var schema = await ReadAsync(sampleId);
        var state = GuidedPaths.FollowSuggestions(schema);
        var item = GuidedItemCatalog.ItemsFor(GuidedStepKind.DefineRelationships, schema, state).Single(candidate => candidate.TargetId == table);

        var value = Suggest(schema, GuidedStepKind.DefineRelationships, item, state).ProposedValue.Relationship!;

        item.Kind.ShouldBe(GuidedItemKind.LinkTable);
        value.Name.ShouldBe(name);
        value.Characteristics.ShouldBeEmpty();
    }

    private Suggestion Suggest(SchemaModel schema, GuidedStepKind step, GuidedItem item, GuidedSessionState? state = null) =>
        _engine.Suggest(step, item, schema, state ?? GuidedSessionState.Start());

    private static Task<SchemaModel> ReadAsync(string sampleId) =>
        new SqliteSchemaReader().ReadAsync(SampleDatabases.Ingested(sampleId), TestContext.Current.CancellationToken);
}
