using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Tests.Fixtures;

namespace TablesToMeaning.Domain.Tests.Guided;

public sealed class GuidedSessionStateTests
{
    [Fact]
    public void Starts_at_step_one_and_advances_on_completion()
    {
        var state = GuidedSessionState.Start();

        var next = state.CompleteCurrentStep();

        state.CurrentStep.ShouldBe(GuidedStepKind.ClassifyTables);
        next.CurrentStep.ShouldBe(GuidedStepKind.NameConcepts);
        next.IsCompleted(GuidedStepKind.ClassifyTables).ShouldBeTrue();
    }

    [Fact]
    public void Replaces_a_decision_for_the_same_item()
    {
        var state = Answers.With(
            Answers.Decided(GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Concept)),
            Answers.Decided(GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Enumeration)));

        state.Decisions.Count.ShouldBe(1);
        state.RoleOf("Genre").ShouldBe(TableRole.Enumeration);
        state.RoleOf("Track").ShouldBe(TableRole.Concept);
    }

    [Fact]
    public void Walkthrough_assumptions_report_the_users_actual_choice()
    {
        var state = Answers.With(
            Answers.Decided(GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Concept)),
            Answers.Decided(GuidedStepKind.NameConcepts, "MediaType", Answers.Name("Media Type")));

        new WalkthroughAssumption(GuidedStepKind.ClassifyTables, "Genre", TableRole.Enumeration, null).Violation(state).ShouldBe("Concept");
        new WalkthroughAssumption(GuidedStepKind.NameConcepts, "MediaType", null, "File Format").Violation(state).ShouldBe("Media Type");
        new WalkthroughAssumption(GuidedStepKind.NameConcepts, "MediaType", null, "media type").Violation(state).ShouldBeNull();
    }
}
