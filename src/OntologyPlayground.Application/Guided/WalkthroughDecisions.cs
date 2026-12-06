using OntologyPlayground.Domain;
using OntologyPlayground.Domain.Guided;
using OntologyPlayground.Domain.Schema;

namespace OntologyPlayground.Application.Guided;

/// <summary>The decisions of someone who follows a walkthrough through steps 1–4 (used to precompute Explore traces).</summary>
public static class WalkthroughDecisions
{
    private static readonly DeterministicSuggestionEngine Engine = new();

    /// <summary>Answers every item with the walkthrough's expectation (the rule suggestion where it has none) and completes steps 1–4.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="walkthrough">The walkthrough.</param>
    /// <returns>The state, at step 5.</returns>
    public static GuidedSessionState Follow(SchemaModel schema, Walkthrough walkthrough)
    {
        var state = GuidedSessionState.Start();
        var provenance = new Provenance(ProvenanceKind.UserAccepted, null, [new Evidence("walkthrough", "Answered as the walkthrough expects.")], null);
        foreach (var step in GuidedSessionState.DecisionSteps)
        {
            foreach (var item in GuidedItemCatalog.ItemsFor(step, schema, state))
            {
                var value = walkthrough.Find(step, item.TargetId)?.Expected ?? Engine.Suggest(step, item, schema, state).ProposedValue;
                state = state.WithDecision(new Decision(step, item.TargetId, value, value, false, provenance));
            }

            state = state.CompleteCurrentStep();
        }

        return state;
    }
}
