using OntologyPlayground.Domain.Guided;
using OntologyPlayground.Domain.Ontology;
using OntologyPlayground.Domain.Tests.Fixtures;

namespace OntologyPlayground.Domain.Tests.Guided;

public sealed class DecisionImpactTests
{
    /// <summary>Steps 1–4 answered with defaults: every table a concept, PlaylistTrack and OrderLine links, one metric.</summary>
    private static GuidedSessionState Completed()
    {
        var state = GuidedSessionState.Start()
            .WithDecision(Answers.Decided(GuidedStepKind.ClassifyTables, "PlaylistTrack", Answers.Role(TableRole.LinkTable)));
        foreach (var step in GuidedSessionState.DecisionSteps)
        {
            foreach (var item in GuidedItemCatalog.ItemsFor(step, MusicSchema.Schema, state).Where(item => state.Find(step, item.TargetId) is null))
            {
                var value = step switch
                {
                    GuidedStepKind.ClassifyTables => Answers.Role(TableRole.Concept),
                    GuidedStepKind.NameConcepts => Answers.Name(item.TargetId),
                    _ => Answers.Relationship("rel" + item.TargetId.Replace(".", string.Empty, StringComparison.Ordinal)),
                };
                state = state.WithDecision(Answers.Decided(step, item.TargetId, value));
            }

            if (step == GuidedStepKind.DefineMetrics)
            {
                state = state.WithDecision(Answers.Decided(step, "custom-1", new DecisionValue(Metric: new MetricValue("Units", null, "OrderLine", "SUM(OrderLine.Quantity)", MetricFormat.Number))));
            }

            state = state.CompleteCurrentStep();
        }

        return state;
    }

    [Fact]
    public void A_new_role_drops_and_adds_items_and_marks_what_depends_on_it()
    {
        var before = Completed();

        var (after, marks) = DecisionImpact.Apply(MusicSchema.Schema, before, Answers.Decided(GuidedStepKind.ClassifyTables, "OrderLine", Answers.Role(TableRole.LinkTable)));

        marks.ShouldContain(new ImpactMark(GuidedStepKind.NameConcepts, "OrderLine", ImpactKind.Dropped, ImpactReason.TargetRemoved, GuidedStepKind.ClassifyTables, "OrderLine"));
        marks.ShouldContain(mark => mark.Step == GuidedStepKind.DefineRelationships && mark.TargetId == "OrderLine.OrderId" && mark.Kind == ImpactKind.Dropped);
        marks.ShouldContain(mark => mark.Step == GuidedStepKind.DefineRelationships && mark.TargetId == "OrderLine" && mark.Kind == ImpactKind.Added);
        marks.ShouldContain(mark => mark.Step == GuidedStepKind.DefineMetrics && mark.TargetId == "custom-1" && mark.Kind == ImpactKind.Review && mark.Reason == ImpactReason.MetricInvalid);
        after.Find(GuidedStepKind.NameConcepts, "OrderLine").ShouldBeNull();
        after.Find(GuidedStepKind.DefineRelationships, "OrderLine").ShouldBeNull();
        after.MarkOf(GuidedStepKind.DefineRelationships, "OrderLine")!.Kind.ShouldBe(ImpactKind.Added);
        after.RoleOf("OrderLine").ShouldBe(TableRole.LinkTable);
    }

    [Fact]
    public void A_role_that_keeps_the_items_marks_them_for_review()
    {
        var (_, marks) = DecisionImpact.Apply(MusicSchema.Schema, Completed(), Answers.Decided(GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Enumeration)));

        marks.ShouldBe(
        [
            new ImpactMark(GuidedStepKind.NameConcepts, "Genre", ImpactKind.Review, ImpactReason.RoleChanged, GuidedStepKind.ClassifyTables, "Genre"),
            new ImpactMark(GuidedStepKind.DefineRelationships, "Track.GenreId", ImpactKind.Review, ImpactReason.RoleChanged, GuidedStepKind.ClassifyTables, "Genre"),
        ]);
    }

    [Fact]
    public void A_new_label_updates_the_relationships_and_metrics_that_use_the_concept()
    {
        var (after, marks) = DecisionImpact.Apply(MusicSchema.Schema, Completed(), Answers.Decided(GuidedStepKind.NameConcepts, "OrderLine", Answers.Name("Order Line")));

        marks.ShouldAllBe(mark => mark.Kind == ImpactKind.Updated && mark.Reason == ImpactReason.LabelChanged);
        marks.Select(mark => mark.TargetId).ShouldBe(["OrderLine.OrderId", "OrderLine.TrackId", "custom-1"], ignoreOrder: true);
        after.Marks!.Count.ShouldBe(3);
    }

    [Fact]
    public void Answering_an_item_clears_its_mark_and_other_marks_stay()
    {
        var (marked, _) = DecisionImpact.Apply(MusicSchema.Schema, Completed(), Answers.Decided(GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Enumeration)));

        var (after, marks) = DecisionImpact.Apply(MusicSchema.Schema, marked, Answers.Decided(GuidedStepKind.NameConcepts, "Genre", Answers.Name("Genre")));

        marks.ShouldBeEmpty();
        after.MarkOf(GuidedStepKind.NameConcepts, "Genre").ShouldBeNull();
        after.MarkOf(GuidedStepKind.DefineRelationships, "Track.GenreId").ShouldNotBeNull();
        after.WithoutMark(GuidedStepKind.DefineRelationships, "Track.GenreId").Marks.ShouldBeEmpty();
        GuidedSessionState.Start().WithoutMark(GuidedStepKind.NameConcepts, "x").Marks.ShouldBeNull();
    }

    [Fact]
    public void Steps_five_and_six_are_available_and_complete_once()
    {
        var state = Completed();

        state.CurrentStep.ShouldBe(GuidedStepKind.AskQuestions);
        var done = state.CompleteCurrentStep().CompleteCurrentStep().CompleteCurrentStep();
        done.CurrentStep.ShouldBe(GuidedStepKind.BreakIt);
        done.CompletedSteps.Count(step => step == GuidedStepKind.BreakIt).ShouldBe(1);
        GuidedSessionState.AvailableSteps.ShouldContain(GuidedStepKind.BreakIt);
    }
}
