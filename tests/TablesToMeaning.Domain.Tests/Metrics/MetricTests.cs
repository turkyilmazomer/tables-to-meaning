using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Guided.Rules;
using TablesToMeaning.Domain.Metrics;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Tests.Fixtures;

namespace TablesToMeaning.Domain.Tests.Metrics;

public sealed class MetricTests
{
    private static readonly GuidedSessionState State = GuidedSessionState.Start();

    [Fact]
    public void The_lexer_reads_quoted_names_text_and_numbers()
    {
        var (tokens, error) = MetricExpressionLexer.Tokenize("SUM(\"Order Details\".[Unit Price] * `q`.x) + 'it''s' - 1.5");

        error.ShouldBeNull();
        tokens.Select(token => (token.Kind, token.Value)).ShouldBe(
        [
            (MetricTokenKind.Identifier, "SUM"), (MetricTokenKind.Symbol, "("), (MetricTokenKind.QuotedIdentifier, "Order Details"),
            (MetricTokenKind.Symbol, "."), (MetricTokenKind.QuotedIdentifier, "Unit Price"), (MetricTokenKind.Symbol, "*"),
            (MetricTokenKind.QuotedIdentifier, "q"), (MetricTokenKind.Symbol, "."), (MetricTokenKind.Identifier, "x"),
            (MetricTokenKind.Symbol, ")"), (MetricTokenKind.Symbol, "+"), (MetricTokenKind.Text, "it's"),
            (MetricTokenKind.Symbol, "-"), (MetricTokenKind.Number, "1.5"),
        ]);
    }

    [Theory]
    [InlineData("", "Enter an expression")]
    [InlineData("SUM(a.b) -- note", "Comments")]
    [InlineData("SUM(a.b) /* note */", "Comments")]
    [InlineData("SUM(a.b); DROP TABLE a", "single expression")]
    [InlineData("SUM(\"a.b)", "closing quote")]
    [InlineData("'open", "closing quote")]
    [InlineData("SUM(a.b) @", "Unexpected character")]
    public void The_lexer_rejects_what_is_not_one_expression(string expression, string message)
    {
        MetricExpressionLexer.Tokenize(expression).Error.ShouldNotBeNull().ShouldContain(message);
    }

    [Fact]
    public void The_lexer_rejects_long_expressions()
    {
        MetricExpressionLexer.Tokenize("SUM(" + new string('a', MetricExpressionLexer.MaxLength) + ")").Error.ShouldNotBeNull().ShouldContain("under");
    }

    [Fact]
    public void The_query_joins_from_the_grain_along_many_to_one_relationships()
    {
        var (query, error) = MetricQueryBuilder.Build(SalesSchema.Schema, State, "Leg", "100.0 * SUM(Leg.PAX_CNT) / SUM(AircraftType.SEAT_CAP)");

        error.ShouldBeNull();
        query!.Sql.ShouldBe(
            "SELECT (100.0 * SUM(Leg.PAX_CNT) / SUM(AircraftType.SEAT_CAP)) AS value FROM \"Leg\""
            + " LEFT JOIN \"Aircraft\" ON \"Leg\".\"REG\" = \"Aircraft\".\"REG\""
            + " LEFT JOIN \"AircraftType\" ON \"Aircraft\".\"TYP_CD\" = \"AircraftType\".\"TYP_CD\" LIMIT 2");
        query.Tables.ShouldBe(["Leg", "Aircraft", "AircraftType"]);
        query.Columns.ShouldBe([new MetricColumn("Leg", "PAX_CNT"), new MetricColumn("AircraftType", "SEAT_CAP")]);
    }

    [Theory]
    [InlineData("Leg", "SUM(PAX_CNT)", "Write columns as Table.Column")]
    [InlineData("Leg", "SUM(\"PAX_CNT\")", "Write columns as Table.Column")]
    [InlineData("Leg", "SUM(Leg.Nope)", "Unknown column Leg.Nope")]
    [InlineData("Nope", "COUNT(*)", "Choose a grain")]
    [InlineData("Leg", "COUNT(Station.STN_CD)", "more than one way")]
    [InlineData("Customer", "SUM(OrderLine.Quantity)", "cannot be reached")]
    public void The_query_explains_what_is_wrong(string grain, string expression, string message)
    {
        MetricQueryBuilder.Build(SalesSchema.Schema, State, grain, expression).Error.ShouldNotBeNull().ShouldContain(message);
    }

    [Fact]
    public void Keywords_and_functions_are_not_columns_and_link_tables_are_no_grain()
    {
        MetricQueryBuilder.Build(SalesSchema.Schema, State, "Leg", "100.0 * SUM(CASE WHEN Leg.DLY_MIN < 15 THEN 1 ELSE 0 END) / COUNT(*)").Error.ShouldBeNull();
        var linkState = Answers.With(Answers.Decided(GuidedStepKind.ClassifyTables, "OrderLine", Answers.Role(TableRole.LinkTable)));
        MetricQueryBuilder.Build(SalesSchema.Schema, linkState, "OrderLine", "COUNT(*)").Error.ShouldNotBeNull().ShouldContain("Choose a grain");
    }

    [Fact]
    public void The_rules_propose_sales_delay_and_utilization_metrics()
    {
        var candidates = MetricRules.Candidates(SalesSchema.Schema, State);

        candidates.Select(candidate => (candidate.Id, candidate.RuleId, candidate.Proposal.Expression)).ShouldBe(
        [
            ("revenue", "MT1", "SUM(OrderLine.UnitPrice * OrderLine.Quantity * (1 - OrderLine.Discount))"),
            ("units-sold", "MT2", "SUM(OrderLine.Quantity)"),
            ("average-order-value", "MT3", "SUM(OrderLine.UnitPrice * OrderLine.Quantity * (1 - OrderLine.Discount)) / COUNT(DISTINCT OrderLine.OrderId)"),
            ("on-time-performance", "MT5", "100.0 * SUM(CASE WHEN Leg.DLY_MIN < 15 THEN 1 ELSE 0 END) / COUNT(*)"),
            ("average-delay", "MT6", "AVG(Leg.DLY_MIN)"),
            ("load-factor", "MT4", "100.0 * SUM(Leg.PAX_CNT) / SUM(AircraftType.SEAT_CAP)"),
        ]);
        candidates[0].Proposal.Label.ShouldBe("Net Revenue");
        candidates.ShouldAllBe(candidate => MetricQueryBuilder.Build(SalesSchema.Schema, State, candidate.Proposal.Grain, candidate.Proposal.Expression).Error == null);
    }

    [Fact]
    public void Without_matching_columns_no_metric_is_proposed()
    {
        MetricRules.Candidates(MusicSchema.Schema, State).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("OrderLine", 100.0, "orderline", 100.005, true, true)]
    [InlineData("OrderLine", 100.0, "OrderLine", 100.02, true, false)]
    [InlineData("OrderLine", 100.0, "Orders", 100.0, false, true)]
    public void Metrics_match_on_grain_and_value(string grain, double value, string expectedGrain, double expectedValue, bool grainMatches, bool valueMatches)
    {
        var actual = new DecisionValue(Metric: new MetricValue("A", null, grain, "SUM(x.y)", MetricFormat.Number, value));
        var expected = new DecisionValue(Metric: new MetricValue("B", null, expectedGrain, "SUM(z.w)", MetricFormat.Currency, expectedValue));

        var match = DecisionMatcher.Match(GuidedStepKind.DefineMetrics, actual, expected);

        match.Fields.Select(field => (field.Field, field.Matched)).ShouldBe([(DecisionField.Grain, grainMatches), (DecisionField.Value, valueMatches)]);
        match.IsMatch.ShouldBe(grainMatches && valueMatches);
    }

    [Fact]
    public void An_unknown_value_never_matches()
    {
        DecisionMatcher.SameValue(null, 1).ShouldBeFalse();
        DecisionMatcher.SameValue(0, 0).ShouldBeTrue();
        DecisionMatcher.Match(GuidedStepKind.DefineMetrics, new DecisionValue(), new DecisionValue()).IsMatch.ShouldBeFalse();
    }

    [Fact]
    public void Identifiers_are_quoted_only_when_needed()
    {
        SqlIdentifier.Reference("Order Details", "UnitPrice").ShouldBe("\"Order Details\".UnitPrice");
        SqlIdentifier.Reference("t", "case").ShouldBe("t.\"case\"");
        SqlIdentifier.Quote("a\"b").ShouldBe("\"a\"\"b\"");
    }
}
