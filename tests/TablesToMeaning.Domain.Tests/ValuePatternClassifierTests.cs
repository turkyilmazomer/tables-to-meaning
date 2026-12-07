using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Domain.Tests;

public sealed class ValuePatternClassifierTests
{
    [Fact]
    public void Detects_emails() =>
        Classify("contact", "a@example.com", "b.c@mail.co.uk").ShouldBe(ValuePattern.Email);

    [Fact]
    public void Detects_iso_dates_and_date_times() =>
        Classify("placed", "2024-01-01", "2024-02-03 10:00:00", "1998-03-26 00:00:00.000").ShouldBe(ValuePattern.Date);

    [Fact]
    public void Detects_iso_country_codes() =>
        Classify("country", "TR", "DE", "US").ShouldBe(ValuePattern.IsoCountryCode);

    [Fact]
    public void Detects_three_letter_codes_that_are_not_country_codes() =>
        Classify("currency", "EUR", "USD", "TRY").ShouldBe(ValuePattern.ThreeLetterCode);

    [Fact]
    public void Detects_numeric_ids_only_for_identifier_like_columns()
    {
        Classify("CustomerId", "1", "2", "3").ShouldBe(ValuePattern.NumericId);
        ValuePatternClassifier.Classify("Code", isPrimaryKey: true, ["1", "2"]).ShouldBe(ValuePattern.NumericId);
        Classify("Quantity", "1", "2", "3").ShouldBe(ValuePattern.None);
    }

    [Fact]
    public void Requires_the_match_threshold()
    {
        var nineteenEmails = Enumerable.Range(1, 19).Select(i => $"u{i}@example.com").Append("not an email").ToArray();
        var eighteenEmails = Enumerable.Range(1, 18).Select(i => $"u{i}@example.com").Append("x").Append("y").ToArray();

        Classify("email", nineteenEmails).ShouldBe(ValuePattern.Email);
        Classify("email", eighteenEmails).ShouldBe(ValuePattern.None);
    }

    [Fact]
    public void Returns_none_for_empty_samples() =>
        Classify("anything").ShouldBe(ValuePattern.None);

    [Fact]
    public void Production_keeps_a_100_ms_match_timeout_and_tests_run_with_a_generous_one()
    {
        ValuePatternClassifier.DefaultMatchTimeout.ShouldBe(TimeSpan.FromMilliseconds(100));
        ValuePatternClassifier.MatchTimeout.ShouldBe(TestTimeouts.PatternMatch);
    }

    private static ValuePattern Classify(string column, params string[] values) =>
        ValuePatternClassifier.Classify(column, isPrimaryKey: false, values);
}
