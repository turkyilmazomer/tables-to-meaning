using OntologyPlayground.Domain.Metrics;
using OntologyPlayground.Domain.Querying;
using OntologyPlayground.Domain.Tests.Fixtures;

namespace OntologyPlayground.Domain.Tests.Querying;

public sealed class MetricMacrosTests
{
    private static readonly MacroMetric Revenue = new("revenue", "SUM(OrderLine.Quantity * Track.TrackId)", "OrderLine");
    private static readonly MacroMetric Units = new("units", "SUM(\"OrderLine\".Quantity)", "OrderLine");

    [Fact]
    public void Expands_a_macro_with_the_aliases_the_query_uses()
    {
        var sql = "SELECT g.Name, {{metric:revenue}} AS revenue FROM OrderLine ol JOIN Track AS t ON t.TrackId = ol.TrackId JOIN Genre g ON g.GenreId = t.GenreId GROUP BY g.Name";

        var expansion = MetricMacros.Expand(sql, [Revenue], MusicSchema.Schema);

        expansion.Error.ShouldBeNull();
        expansion.Sql.ShouldBe("SELECT g.Name, (SUM(ol.Quantity * t.TrackId)) AS revenue FROM OrderLine ol JOIN Track AS t ON t.TrackId = ol.TrackId JOIN Genre g ON g.GenreId = t.GenreId GROUP BY g.Name");
        expansion.MetricIds.ShouldBe(["revenue"]);
    }

    [Fact]
    public void Keeps_table_names_without_aliases_and_rewrites_quoted_qualifiers()
    {
        var expansion = MetricMacros.Expand("SELECT {{ metric:units }}, {{metric:units}} FROM OrderLine", [Units], MusicSchema.Schema);

        expansion.Sql.ShouldBe("SELECT (SUM(OrderLine.Quantity)), (SUM(OrderLine.Quantity)) FROM OrderLine");
        expansion.MetricIds.ShouldBe(["units"]);
    }

    [Fact]
    public void Leaves_queries_without_macros_and_text_literals_alone()
    {
        var plain = MetricMacros.Expand("SELECT 'OrderLine.Quantity' FROM OrderLine", [Units], MusicSchema.Schema);
        var literal = MetricMacros.Expand("SELECT {{metric:text}} FROM OrderLine o", [new MacroMetric("text", "MAX(CASE WHEN OrderLine.Quantity > 1 THEN 'OrderLine.x' END)", "OrderLine")], MusicSchema.Schema);

        plain.Sql.ShouldBe("SELECT 'OrderLine.Quantity' FROM OrderLine");
        plain.MetricIds.ShouldBeEmpty();
        literal.Sql.ShouldBe("SELECT (MAX(CASE WHEN o.Quantity > 1 THEN 'OrderLine.x' END)) FROM OrderLine o");
    }

    [Theory]
    [InlineData("SELECT {{metric:nope}} FROM OrderLine", "There is no metric nope. Metrics you can use: revenue.")]
    [InlineData("SELECT {{metric:revenue}} FROM OrderLine", "the query must read Track in FROM or JOIN")]
    [InlineData("SELECT {{metric:revenue}} FROM OrderLine a JOIN OrderLine b ON a.OrderId = b.OrderId JOIN Track t ON t.TrackId = a.TrackId", "OrderLine is read more than once")]
    [InlineData("SELECT {{metric:revenue}} FROM OrderLine o JOIN Track t ON 1 = 1 WHERE x = 'open", "closing quote")]
    public void Explains_why_a_macro_cannot_be_expanded(string sql, string message)
    {
        var expansion = MetricMacros.Expand(sql, [Revenue], MusicSchema.Schema);

        expansion.Sql.ShouldBeNull();
        expansion.Error.ShouldNotBeNull().ShouldContain(message);
    }

    [Fact]
    public void Finds_tables_and_aliases_in_from_join_and_comma_lists()
    {
        var (tokens, error) = MetricExpressionLexer.TokenizeQuery("""
            WITH chain(id) AS (SELECT EmployeeId FROM Employee) -- a comment
            SELECT * FROM Album a, Artist AS ar, (SELECT 1) s /* sub */ LEFT JOIN chain c ON 1 = 1 JOIN "Track" WHERE a.ArtistId = ar.ArtistId;
            """);

        error.ShouldBeNull();
        SqlTableReferences.Find(tokens, MusicSchema.Schema).ShouldBe(
        [
            new SqlTableReference("Employee", "Employee"),
            new SqlTableReference("Album", "a"),
            new SqlTableReference("Artist", "ar"),
            new SqlTableReference("Track", "Track"),
        ]);
    }

    [Fact]
    public void Lists_the_tables_of_an_expression()
    {
        MetricReferences.Tables("SUM(\"Order Details\".UnitPrice * \"Order Details\".Quantity) / COUNT(DISTINCT Orders.OrderID)").ShouldBe(["Order Details", "Orders"]);
        MetricReferences.Tables("SUM(x -- y)").ShouldBeEmpty();
        MetricExpressionLexer.TokenizeQuery(new string('x', MetricExpressionLexer.MaxQueryLength + 1)).Error.ShouldNotBeNull();
        MetricExpressionLexer.TokenizeQuery("SELECT 1 /* open").Error.ShouldNotBeNull().ShouldContain("*/");
    }
}
