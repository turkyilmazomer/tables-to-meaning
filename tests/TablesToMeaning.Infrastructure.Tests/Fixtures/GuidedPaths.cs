using TablesToMeaning.Application.Guided;
using TablesToMeaning.Domain;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Infrastructure.Tests.Fixtures;

/// <summary>Builds guided states by following the walkthrough or the rule suggestions through steps 1–3.</summary>
public static class GuidedPaths
{
    private static readonly DeterministicSuggestionEngine Engine = new();

    /// <summary>Answers every item with the walkthrough's expectation; fails when an item has no expectation.</summary>
    public static GuidedSessionState FollowWalkthrough(SchemaModel schema, Walkthrough walkthrough) =>
        Follow(schema, (step, item, _) => walkthrough.Find(step, item.TargetId)?.Expected
            ?? throw new InvalidOperationException($"The walkthrough has no answer for {step} {item.TargetId}."));

    /// <summary>Answers every item with the rule suggestion.</summary>
    public static GuidedSessionState FollowSuggestions(SchemaModel schema) =>
        Follow(schema, (step, item, state) => Engine.Suggest(step, item, schema, state).ProposedValue);

    private static GuidedSessionState Follow(SchemaModel schema, Func<GuidedStepKind, GuidedItem, GuidedSessionState, DecisionValue> answer)
    {
        var state = GuidedSessionState.Start();
        foreach (var step in GuidedSessionState.AvailableSteps)
        {
            foreach (var item in GuidedItemCatalog.ItemsFor(step, schema, state))
            {
                var value = answer(step, item, state);
                state = state.WithDecision(new Decision(step, item.TargetId, value, value, false, new Provenance(ProvenanceKind.UserAccepted, null, [], null)));
            }

            state = state.CompleteCurrentStep();
        }

        return state;
    }
}
