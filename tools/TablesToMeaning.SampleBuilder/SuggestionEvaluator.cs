using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.Suggestions;
using TablesToMeaning.Domain;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Domain.Suggestions;

namespace TablesToMeaning.SampleBuilder;

/// <summary>Matched items of one step. <see cref="Structure"/> ignores relationship names (direction and characteristics only).</summary>
internal sealed record StepScore(int Matched, int Structure, int Total)
{
    public static StepScore operator +(StepScore left, StepScore right) =>
        new(left.Matched + right.Matched, left.Structure + right.Structure, left.Total + right.Total);
}

/// <summary>Scores of one way of suggesting, per step, plus items the walkthrough does not know (wrong extra references).</summary>
internal sealed record ColumnScore(IReadOnlyDictionary<GuidedStepKind, StepScore> Steps, int ExtraItems)
{
    public StepScore Total => Steps.Values.Aggregate(new StepScore(0, 0, 0), (sum, step) => sum + step);
}

/// <summary>Picks the suggestion to score for an item (null when the source has none).</summary>
internal delegate Suggestion? SuggestionPicker(GuidedStepKind step, GuidedItem item, SchemaModel schema, GuidedSessionState state);

/// <summary>
/// Compares suggestions with a sample's walkthrough. Every walkthrough item counts; an item the schema does not have
/// (a reference nobody found) or that the source does not suggest is a miss. Matching uses <see cref="DecisionMatcher"/>,
/// the same comparison as the in-app counter. Later steps see the walkthrough's earlier answers.
/// </summary>
internal static class SuggestionEvaluator
{
    private static readonly DeterministicSuggestionEngine Rules = new();

    /// <summary>The steps AI suggestions cover (step 4 metrics have rule suggestions only).</summary>
    public static readonly IReadOnlyList<GuidedStepKind> Steps = [GuidedStepKind.ClassifyTables, GuidedStepKind.NameConcepts, GuidedStepKind.DefineRelationships];

    public static SuggestionPicker RulesOnly { get; } = (step, item, schema, state) => Rules.Suggest(step, item, schema, state);

    public static SuggestionPicker AiOnly(LlmSuggestionSet set) => (step, item, _, _) => SuggestionMerger.FindLlm(step, item, set);

    public static SuggestionPicker Policy(LlmSuggestionSet set, StepPolicy policy)
    {
        var steps = SuggestionEvaluator.Steps.ToDictionary(step => step, _ => policy);
        var merger = new SuggestionMerger(Rules, new SuggestionPolicySettings(SuggestionPolicySettings.DefaultThreshold, steps));
        return (step, item, schema, state) => merger.Suggest(step, item, schema, state, set).Applied;
    }

    public static ColumnScore Score(SchemaModel schema, Walkthrough walkthrough, SuggestionPicker pick)
    {
        var state = GuidedSessionState.Start();
        var steps = new Dictionary<GuidedStepKind, StepScore>();
        var extra = 0;
        foreach (var step in SuggestionEvaluator.Steps)
        {
            var items = GuidedItemCatalog.ItemsFor(step, schema, state).ToDictionary(item => item.TargetId, StringComparer.OrdinalIgnoreCase);
            var expected = walkthrough.Steps.FirstOrDefault(candidate => candidate.Step == step)?.Items ?? [];
            steps[step] = expected
                .Select(walkthroughItem => ScoreItem(step, walkthroughItem, items, schema, state, pick))
                .Aggregate(new StepScore(0, 0, 0), (sum, score) => sum + score);
            extra += items.Keys.Count(target => walkthrough.Find(step, target) is null);
            state = Answer(step, items.Values, walkthrough, schema, state).CompleteCurrentStep();
        }

        return new ColumnScore(steps, extra);
    }

    private static StepScore ScoreItem(
        GuidedStepKind step,
        WalkthroughItem expected,
        Dictionary<string, GuidedItem> items,
        SchemaModel schema,
        GuidedSessionState state,
        SuggestionPicker pick)
    {
        var suggestion = items.TryGetValue(expected.TargetId, out var item) ? pick(step, item, schema, state) : null;
        if (suggestion is null)
        {
            return new StepScore(0, 0, 1);
        }

        var match = DecisionMatcher.Match(step, suggestion.ProposedValue, expected.Expected);
        var structure = step == GuidedStepKind.DefineRelationships
            ? match.Fields.Where(field => field.Field is DecisionField.Direction or DecisionField.Characteristics).All(field => field.Matched)
            : match.IsMatch;
        return new StepScore(match.IsMatch ? 1 : 0, structure ? 1 : 0, 1);
    }

    /// <summary>Records the walkthrough's answers (the rule suggestion for items it does not know) so later steps see them.</summary>
    private static GuidedSessionState Answer(GuidedStepKind step, IEnumerable<GuidedItem> items, Walkthrough walkthrough, SchemaModel schema, GuidedSessionState state)
    {
        foreach (var item in items)
        {
            var value = walkthrough.Find(step, item.TargetId)?.Expected ?? Rules.Suggest(step, item, schema, state).ProposedValue;
            state = state.WithDecision(new Decision(step, item.TargetId, value, value, false, new Provenance(ProvenanceKind.UserAccepted, null, [], null)));
        }

        return state;
    }
}
