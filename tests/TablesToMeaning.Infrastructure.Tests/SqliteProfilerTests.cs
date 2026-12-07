using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Infrastructure.Sqlite;
using TablesToMeaning.Infrastructure.Tests.Fixtures;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class SqliteProfilerTests
{
    [Fact]
    public async Task Profiles_nulls_distinct_values_extremes_and_patterns()
    {
        var profiles = await ProfileTestDatabaseAsync();

        var customers = profiles.Single(profile => profile.Table == "customers");
        var email = customers.Columns.Single(column => column.Column == "email");
        email.NullRatio.ShouldBe(0.05);
        email.DistinctCount.ShouldBe(19);
        email.Pattern.ShouldBe(ValuePattern.Email);

        var country = customers.Columns.Single(column => column.Column == "country");
        country.Pattern.ShouldBe(ValuePattern.IsoCountryCode);
        country.TopValues.Count.ShouldBe(4);

        var id = customers.Columns.Single(column => column.Column == "id");
        id.Min.ShouldBe("1");
        id.Max.ShouldBe("20");
        id.Pattern.ShouldBe(ValuePattern.NumericId);
    }

    [Fact]
    public async Task Orders_top_values_by_frequency_then_value()
    {
        var profiles = await ProfileTestDatabaseAsync();

        var carrier = profiles.Single(profile => profile.Table == "shipments").Columns.Single(column => column.Column == "carrier");

        carrier.TopValues.ShouldBe(["DHL", "UPS"]);
    }

    [Fact]
    public async Task Detects_dates_and_ignores_binary_values()
    {
        var profiles = await ProfileTestDatabaseAsync();
        var orders = profiles.Single(profile => profile.Table == "orders");

        orders.Columns.Single(column => column.Column == "placed_at").Pattern.ShouldBe(ValuePattern.Date);

        var note = orders.Columns.Single(column => column.Column == "note");
        note.NullRatio.ShouldBe(0.9);
        note.TopValues.ShouldBeEmpty();
        note.Min.ShouldBeNull();
        note.Pattern.ShouldBe(ValuePattern.None);
    }

    private static async Task<IReadOnlyList<TableProfile>> ProfileTestDatabaseAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var database = await TestDatabase.CreateAsync("no-foreign-keys.sql", cancellationToken);
        var schema = await new SqliteSchemaReader().ReadAsync(database.AsIngested(), cancellationToken);
        return await new SqliteProfiler().ProfileAsync(database.AsIngested(), schema, cancellationToken);
    }
}
