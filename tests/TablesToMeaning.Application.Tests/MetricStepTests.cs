using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Application.Suggestions;
using TablesToMeaning.Application.Tests.Fakes;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Tests.Fixtures;

namespace TablesToMeaning.Application.Tests;

/// <summary>Step 4: rule metrics, computed through the guard, choices in Explore, metrics the user adds.</summary>
public sealed class MetricStepTests
{
    private static readonly MetricValue Revenue = new("Revenue", "Money.", "OrderLine", "SUM(OrderLine.UnitPrice * OrderLine.Quantity * (1 - OrderLine.Discount))", MetricFormat.Currency);
    private static readonly MetricValue Gross = new("Gross", null, "OrderLine", "SUM(OrderLine.UnitPrice * OrderLine.Quantity)", MetricFormat.Currency);

    private readonly InMemorySessionStore _store = new();
    private readonly SessionId _sessionId = SessionId.New();
    private readonly FakeKnowledgeGraphScheduler _scheduler = new();
    private readonly FakeSqlGuard _guard = new() { Answer = sql => FakeSqlGuard.Value(sql.Contains("(1 - ", StringComparison.Ordinal) ? 90.0 : 100.0) };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Explore_offers_the_walkthrough_answer_and_its_alternatives_without_their_values()
    {
        var service = await CreateAsync(Walkthrough());

        var step = (await service.GetStepAsync(_sessionId, GuidedStepKind.DefineMetrics, Token)).Value!;

        step.Items.Select(item => item.TargetId).ShouldBe(["revenue", "units-sold", "average-order-value", "on-time-performance", "average-delay", "load-factor"]);
        var revenue = step.Items[0].Metric!;
        revenue.Template.ShouldBeNull();
        revenue.Choices.Select(choice => choice.Expression).ShouldBe([Gross.Expression, Revenue.Expression], ignoreOrder: true);
        revenue.Choices.ShouldAllBe(choice => choice.Result == null);
        revenue.Tables.Select(table => table.Name).ShouldContain("OrderLine");
        step.Intro.ShouldBe("Define metrics.");
    }

    [Fact]
    public async Task Build_offers_the_rule_definition_to_confirm()
    {
        var service = await CreateAsync(null);

        var step = (await service.GetStepAsync(_sessionId, GuidedStepKind.DefineMetrics, Token)).Value!;

        step.Items[0].Metric!.Template!.Expression.ShouldBe(Revenue.Expression);
        step.Items[0].Metric!.Choices.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_answer_is_computed_on_the_database_and_scored_by_grain_and_value()
    {
        var service = await CreateAsync(Walkthrough());

        var wrong = (await service.SubmitAsync(_sessionId, GuidedStepKind.DefineMetrics, "revenue", new DecisionValue(Metric: Gross with { Result = 1 }), Token)).Value!;

        wrong.Answer!.Metric!.Result.ShouldBe(100.0);
        wrong.FirstAnswerMatched.ShouldBe(false);
        wrong.Reveal!.Suggestion.ProposedValue.Metric!.Result.ShouldBe(90.0);
        wrong.Reveal.Walkthrough!.Match!.Fields.Select(field => (field.Field, field.Matched)).ShouldBe([(DecisionField.Grain, true), (DecisionField.Value, false)]);
        var right = (await service.SubmitAsync(_sessionId, GuidedStepKind.DefineMetrics, "units-sold", new DecisionValue(Metric: Revenue), Token)).Value!;
        right.Answer!.Metric!.Result.ShouldBe(90.0);
    }

    [Fact]
    public async Task Definitions_that_cannot_be_computed_are_refused_with_the_reason()
    {
        var service = await CreateAsync(null);
        var refusing = await CreateAsync(null, new FakeSqlGuard { Answer = _ => FakeSqlGuard.Refused(GuardErrorKind.NotAllowed, "The function random is not allowed.") });

        var unknown = await service.SubmitAsync(_sessionId, GuidedStepKind.DefineMetrics, "revenue", new DecisionValue(Metric: Revenue with { Expression = "SUM(OrderLine.Nope)" }), Token);
        var refused = await refusing.SubmitAsync(_sessionId, GuidedStepKind.DefineMetrics, "revenue", new DecisionValue(Metric: Revenue), Token);
        var blank = await service.SubmitAsync(_sessionId, GuidedStepKind.DefineMetrics, "revenue", new DecisionValue(Metric: Revenue with { Label = " " }), Token);

        (unknown.Outcome, unknown.Message).ShouldBe((GuidedOutcome.InvalidAnswer, "Unknown column OrderLine.Nope."));
        (refused.Outcome, refused.Message).ShouldBe((GuidedOutcome.InvalidAnswer, "The function random is not allowed."));
        blank.Outcome.ShouldBe(GuidedOutcome.InvalidAnswer);
    }

    [Fact]
    public async Task Metrics_the_user_adds_are_kept_but_not_scored()
    {
        var service = await CreateAsync(Walkthrough());
        var own = new MetricValue("Orders", "Number of orders.", "Orders", "COUNT(*)", MetricFormat.Number);

        var added = await service.AddMetricAsync(_sessionId, own, Token);
        var invalid = await service.AddMetricAsync(_sessionId, own with { Grain = " " }, Token);
        var step = (await service.GetStepAsync(_sessionId, GuidedStepKind.DefineMetrics, Token)).Value!;

        added.Value!.TargetId.ShouldBe("custom-1");
        added.Value.Metric!.Custom.ShouldBeTrue();
        added.Value.FirstAnswerMatched.ShouldBeNull();
        added.Value.Answer!.Metric!.Result.ShouldBe(100.0);
        invalid.Outcome.ShouldBe(GuidedOutcome.InvalidAnswer);
        step.Items.Count.ShouldBe(7);
        step.Counter.Total.ShouldBe(6);
        step.Counter.Answered.ShouldBe(0);
    }

    [Fact]
    public async Task At_most_ten_metrics_can_be_added()
    {
        var service = await CreateAsync(null);
        var own = new MetricValue("Orders", null, "Orders", "COUNT(*)", MetricFormat.Number);
        for (var index = 0; index < GuidedSessionService.MaxCustomMetrics; index++)
        {
            (await service.AddMetricAsync(_sessionId, own, Token)).Outcome.ShouldBe(GuidedOutcome.Ok);
        }

        (await service.AddMetricAsync(_sessionId, own, Token)).Message.ShouldBe("You can add up to 10 metrics.");
    }

    [Fact]
    public async Task Checking_a_metric_returns_the_value_and_the_query()
    {
        var service = await CreateAsync(null);

        var check = (await service.CheckMetricAsync(_sessionId, "Leg", "100.0 * SUM(Leg.PAX_CNT) / SUM(AircraftType.SEAT_CAP)", Token)).Value!;

        check.Value.ShouldBe(100.0);
        check.Sql.ShouldNotBeNull().ShouldContain("LEFT JOIN \"AircraftType\"");
        (await service.CheckMetricAsync(SessionId.New(), "Leg", "COUNT(*)", Token)).Outcome.ShouldBe(GuidedOutcome.SessionNotFound);
    }

    [Fact]
    public async Task Checking_a_metric_needs_step_three()
    {
        var early = await CreateAsync(null, completed: [GuidedStepKind.ClassifyTables]);

        (await early.CheckMetricAsync(_sessionId, "Leg", "COUNT(*)", Token)).Outcome.ShouldBe(GuidedOutcome.StepNotAvailable);
        (await early.AddMetricAsync(_sessionId, Revenue, Token)).Outcome.ShouldBe(GuidedOutcome.StepNotAvailable);
    }

    [Fact]
    public async Task Completing_step_three_queues_the_knowledge_graph_and_auto_mode_finishes_step_four()
    {
        var service = await CreateAsync(null, completed: [GuidedStepKind.ClassifyTables, GuidedStepKind.NameConcepts]);
        foreach (var item in (await service.GetStepAsync(_sessionId, GuidedStepKind.DefineRelationships, Token)).Value!.Items)
        {
            await service.RevealAsync(_sessionId, GuidedStepKind.DefineRelationships, item.TargetId, Token);
        }

        await service.CompleteAsync(_sessionId, GuidedStepKind.DefineRelationships, Token);
        await service.AutoAsync(_sessionId, Token);

        _scheduler.Scheduled.ShouldBe([_sessionId]);
        var state = (GuidedSessionState)_store.Artifacts[(_sessionId, SessionArtifact.Guided)];
        state.IsCompleted(GuidedStepKind.DefineMetrics).ShouldBeTrue();
        state.Decisions.Where(decision => decision.Step == GuidedStepKind.DefineMetrics).ShouldAllBe(decision => decision.Value.Metric!.Result != null);
    }

    private static Walkthrough Walkthrough() => new(
        "sales",
        [
            new WalkthroughStep(
                GuidedStepKind.DefineMetrics,
                "Define metrics.",
                [new WalkthroughItem("revenue", new DecisionValue(Metric: Revenue), "Net of discounts.", [], [new DecisionValue(Metric: Gross)])]),
        ]);

    private async Task<GuidedSessionService> CreateAsync(Walkthrough? walkthrough, FakeSqlGuard? guard = null, GuidedStepKind[]? completed = null)
    {
        completed ??= [GuidedStepKind.ClassifyTables, GuidedStepKind.NameConcepts, GuidedStepKind.DefineRelationships];
        if (await _store.FindAsync(_sessionId, Token) is null)
        {
            await _store.CreateFromSampleAsync(_sessionId, FakeSampleCatalog.Chinook, Token);
            await _store.WriteArtifactAsync(_sessionId, SessionArtifact.Schema, new SessionSchema(SalesSchema.Schema, []), Token);
            await _store.SetStatusAsync(_sessionId, SessionStatus.Completed, Token);
            await _store.WriteArtifactAsync(_sessionId, SessionArtifact.Guided, new GuidedSessionState(completed.Length == 0 ? GuidedStepKind.ClassifyTables : completed[^1] + 1, completed, []), Token);
        }

        return new GuidedSessionService(
            _store,
            new SuggestionMerger(new DeterministicSuggestionEngine(), SuggestionPolicySettings.Default),
            new FakeWalkthroughRepository(walkthrough),
            new StubAdapters(),
            new PipelineSettings(PipelineSettings.DefaultBaseIri),
            new SessionLocks(),
            FakeKnowledgeGraphScheduler.Access(guard ?? _guard, _scheduler));
    }
}
