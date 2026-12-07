using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Guided.Rules;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Application.Guided;

/// <summary>Suggestions from the deterministic rules (C1–C3, N1–N4, R1–R6, MT1–MT6).</summary>
public sealed class DeterministicSuggestionEngine : ISuggestionEngine
{
    /// <summary>Rule identifier for metrics the user added (they have no rule suggestion).</summary>
    public const string CustomRule = "custom";

    /// <inheritdoc />
    public Suggestion Suggest(GuidedStepKind stepKind, GuidedItem item, SchemaModel schema, GuidedSessionState state)
    {
        var outcome = stepKind switch
        {
            GuidedStepKind.ClassifyTables => ClassificationRules.Suggest(schema, item.Table!),
            GuidedStepKind.NameConcepts => NamingRules.Suggest(item.Table!.Name),
            GuidedStepKind.DefineRelationships when item.Kind == GuidedItemKind.LinkTable =>
                RelationshipRules.SuggestForLinkTable(item.Table!, item.LinkKeys, state),
            GuidedStepKind.DefineRelationships => RelationshipRules.SuggestForForeignKey(item.ForeignKey!, state),
            GuidedStepKind.DefineMetrics => item.Metric is { } candidate
                ? new RuleOutcome(new DecisionValue(Metric: candidate.Proposal), candidate.RuleId, [candidate.Reason])
                : new RuleOutcome(new DecisionValue(Metric: new MetricValue(string.Empty, null, string.Empty, string.Empty, MetricFormat.Number)), CustomRule, [RuleReason.Of("metric.custom")]),
            _ => throw new ArgumentOutOfRangeException(nameof(stepKind), stepKind, "No suggestions for this step yet."),
        };

        return new Suggestion(
            $"{stepKind}:{item.TargetId}",
            stepKind,
            item.TargetId,
            outcome.Value,
            new Provenance(ProvenanceKind.Suggested, null, [.. outcome.Reasons.Select(reason => Evidence.Coded(outcome.RuleId, reason))], null));
    }
}
