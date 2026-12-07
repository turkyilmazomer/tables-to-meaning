using TablesToMeaning.Domain;
using TablesToMeaning.Infrastructure.Sqlite;
using TablesToMeaning.Infrastructure.Tests.Fixtures;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class SqliteSchemaReaderTests
{
    private readonly SqliteSchemaReader _reader = new();

    [Fact]
    public async Task Reads_Chinook_tables_keys_and_declared_foreign_keys()
    {
        var schema = await _reader.ReadAsync(SampleDatabases.Ingested(SampleDatabases.Chinook), TestContext.Current.CancellationToken);

        schema.Tables.Select(table => table.Name).ShouldBe(
            ["Album", "Artist", "Customer", "Employee", "Genre", "Invoice", "InvoiceLine", "MediaType", "Playlist", "PlaylistTrack", "Track"]);
        schema.ForeignKeys.Count.ShouldBe(11);
        schema.ForeignKeys.ShouldAllBe(foreignKey => foreignKey.Provenance.Kind == ProvenanceKind.DirectMapping);

        var playlistTrack = schema.FindTable("PlaylistTrack").ShouldNotBeNull();
        playlistTrack.GetPrimaryKey().Select(column => column.Name).ShouldBe(["PlaylistId", "TrackId"]);
        playlistTrack.RowCount.ShouldBe(8715);

        var track = schema.FindTable("Track").ShouldNotBeNull();
        track.FindColumn("TrackId").ShouldNotBeNull().IsUnique.ShouldBeTrue();
        track.FindColumn("Composer").ShouldNotBeNull().IsNullable.ShouldBeTrue();
    }

    [Fact]
    public async Task Reads_self_referencing_foreign_keys()
    {
        var schema = await _reader.ReadAsync(SampleDatabases.Ingested(SampleDatabases.Chinook), TestContext.Current.CancellationToken);

        var reportsTo = schema.ForeignKeys.Single(foreignKey => foreignKey.FromColumns.SequenceEqual(["ReportsTo"]));
        reportsTo.IsSelfReference.ShouldBeTrue();
        reportsTo.ToColumns.ShouldBe(["EmployeeId"]);
    }

    [Fact]
    public async Task Reads_Northwind_tables_with_spaces_and_skips_views()
    {
        var schema = await _reader.ReadAsync(SampleDatabases.Ingested(SampleDatabases.Northwind), TestContext.Current.CancellationToken);

        schema.Tables.Count.ShouldBe(13);
        schema.FindTable("Order Details").ShouldNotBeNull().RowCount.ShouldBe(2155);
        schema.Tables.ShouldNotContain(table => table.Name == "Invoices");
        schema.ForeignKeys.Count.ShouldBe(13);
    }

    [Fact]
    public async Task Reads_declared_foreign_keys_only_from_the_test_database()
    {
        await using var database = await TestDatabase.CreateAsync("no-foreign-keys.sql", TestContext.Current.CancellationToken);

        var schema = await _reader.ReadAsync(database.AsIngested(), TestContext.Current.CancellationToken);

        schema.ForeignKeys.Single().Id.ShouldBe("shipments.order_id->orders.id");
    }
}
