using OntologyPlayground.Domain.Querying;

namespace OntologyPlayground.Domain.Tests.Querying;

public sealed class ResultComparerTests
{
    private static readonly ResultTable Gold = new(["Name", "revenue"], [["Rock", 826.65], ["Latin", 382.14]]);

    [Fact]
    public void Ignores_row_order_column_names_column_order_and_extra_columns()
    {
        var actual = new ResultTable(["GenreId", "total", "genre"], [[7L, 382.1399999, "Latin"], [1L, 826.6512, "Rock "]]);

        ResultComparer.Compare(Gold, actual).ShouldBe(new ResultComparison(true, null));
    }

    [Theory]
    [InlineData(830.0, "The values differ")]
    [InlineData(0.0, "The values differ")]
    public void Numbers_must_match_within_the_tolerance(double revenue, string reason)
    {
        var actual = new ResultTable(["Name", "revenue"], [["Rock", revenue], ["Latin", 382.14]]);

        var comparison = ResultComparer.Compare(Gold, actual);

        comparison.Matched.ShouldBeFalse();
        comparison.Reason.ShouldNotBeNull().ShouldContain(reason);
    }

    [Fact]
    public void Row_and_column_counts_must_fit()
    {
        ResultComparer.Compare(Gold, new ResultTable(["Name", "revenue"], [["Rock", 826.65]])).Reason.ShouldBe("Expected 2 row(s), got 1.");
        ResultComparer.Compare(Gold, new ResultTable(["Name"], [["Rock"], ["Latin"]])).Reason.ShouldBe("Expected at least 2 column(s), got 1.");
        ResultComparer.Compare(new ResultTable(["n"], []), new ResultTable(["x"], [])).Matched.ShouldBeTrue();
    }

    [Fact]
    public void Tries_other_column_assignments_when_values_repeat()
    {
        var gold = new ResultTable(["a", "b"], [[1L, 2L], [2L, 1L]]);
        var actual = new ResultTable(["x", "y"], [[1L, 2L], [2L, 1L]]);
        var crossed = new ResultTable(["x", "y"], [[1L, 1L], [2L, 2L]]);

        ResultComparer.Compare(gold, actual).Matched.ShouldBeTrue();
        ResultComparer.Compare(gold, crossed).Matched.ShouldBeFalse();
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(null, 0L, false)]
    [InlineData(4L, 4.0, true)]
    [InlineData("4", 4L, true)]
    [InlineData(" Western ", "Western", true)]
    [InlineData("rock", "Rock", false)]
    [InlineData(617085.2, 617085.1953, true)]
    [InlineData(80.17, 80.33, false)]
    public void Values_compare_as_numbers_or_trimmed_text(object? left, object? right, bool equal) =>
        ResultComparer.ValueEquals(left, right).ShouldBe(equal);
}
