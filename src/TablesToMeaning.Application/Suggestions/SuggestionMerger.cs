using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Domain.Suggestions;

namespace TablesToMeaning.Application.Suggestions;

/// <summary>The rule suggestion, the AI suggestion (if any), and the one the policy applies.</summary>
/// <param name="Rule">Deterministic suggestion.</param>
/// <param name="Llm">AI suggestion, when one exists for the item.</param>
/// <param name="Applied">What "show suggestion" and Auto mode apply.</param>
/// <param name="AppliedSource">Where <paramref name="Applied"/> comes from.</param>
public sealed record SuggestionPair(Suggestion Rule, Suggestion? Llm, Suggestion Applied, SuggestionSource AppliedSource);

/// <summary>Combines rule and AI suggestions under the per-step policy.</summary>
public sealed class SuggestionMerger(ISuggestionEngine rules, SuggestionPolicySettings policy)
{
    /// <summary>Suggests an answer for an item.</summary>
    /// <param name="step">The step.</param>
    /// <param name="item">The item.</param>
    /// <param name="schema">The schema.</param>
    /// <param name="state">The guided state.</param>
    /// <param name="llm">AI suggestions, if any.</param>
    /// <returns>The pair and the applied choice.</returns>
    public SuggestionPair Suggest(GuidedStepKind step, GuidedItem item, SchemaModel schema, GuidedSessionState state, LlmSuggestionSet? llm)
    {
        var rule = rules.Suggest(step, item, schema, state);
        var ai = FindLlm(step, item, llm);
        var confident = ai is not null && (ai.Provenance.Confidence ?? 0) >= policy.ConfidenceThreshold;
        var useAi = confident && policy.For(step) switch
        {
            StepPolicy.LlmFirst => true,
            StepPolicy.RuleFirst => SuggestionPolicySettings.DefaultRules.Contains(rule.Rule),
            _ => false,
        };
        return useAi ? new SuggestionPair(rule, ai, ai!, SuggestionSource.Llm) : new SuggestionPair(rule, ai, rule, SuggestionSource.Rule);
    }

    /// <summary>Finds the AI suggestion for an item.</summary>
    /// <param name="step">The step.</param>
    /// <param name="item">The item.</param>
    /// <param name="llm">AI suggestions.</param>
    /// <returns>The suggestion, or <see langword="null"/>.</returns>
    public static Suggestion? FindLlm(GuidedStepKind step, GuidedItem item, LlmSuggestionSet? llm)
    {
        if (llm is null)
        {
            return null;
        }

        return step switch
        {
            GuidedStepKind.ClassifyTables => From(llm, item.TargetId, step, item.TargetId, table => table.Role is { } role ? (new DecisionValue(Role: role.Value), role.Confidence, role.Rationale, role.Evidence) : null),
            GuidedStepKind.NameConcepts => From(llm, item.TargetId, step, item.TargetId, table => table.Name is { } name ? (new DecisionValue(Name: name.Value), name.Confidence, name.Rationale, name.Evidence) : null),
            GuidedStepKind.DefineRelationships => Relationship(llm, item),
            _ => null,
        };
    }

    private static Suggestion? Relationship(LlmSuggestionSet llm, GuidedItem item)
    {
        var table = item.Kind == GuidedItemKind.LinkTable ? item.TargetId : item.ForeignKey!.FromTable;
        return From(llm, table, GuidedStepKind.DefineRelationships, item.TargetId, suggestion =>
        {
            var proposal = suggestion.Relationships.FirstOrDefault(relationship => string.Equals(relationship.TargetId, item.TargetId, StringComparison.OrdinalIgnoreCase))?.Proposal;
            if (proposal is not null)
            {
                return (new DecisionValue(Relationship: proposal.Value), proposal.Confidence, proposal.Rationale, proposal.Evidence);
            }

            var candidate = item.ForeignKey is { } foreignKey
                ? suggestion.CandidateReferences.FirstOrDefault(reference => foreignKey.FromColumns.Count == 1 && string.Equals(reference.Column, foreignKey.FromColumns[0], StringComparison.OrdinalIgnoreCase))
                : null;
            if (candidate is null)
            {
                return null;
            }

            IReadOnlyList<PropertyCharacteristic> characteristics = item.ForeignKey!.IsSelfReference ? [] : [PropertyCharacteristic.Functional];
            var value = new RelationshipValue(candidate.Name, RelationshipDirection.Forward, characteristics, item.ForeignKey.IsSelfReference, null);
            return (new DecisionValue(Relationship: value), candidate.Confidence, candidate.Rationale, (IReadOnlyList<Evidence>)[]);
        });
    }

    private static Suggestion? From(
        LlmSuggestionSet llm,
        string table,
        GuidedStepKind step,
        string targetId,
        Func<LlmTableSuggestion, (DecisionValue Value, double Confidence, string Rationale, IReadOnlyList<Evidence> Evidence)?> pick)
    {
        var suggestion = llm.Find(table);
        if (suggestion is null || pick(suggestion) is not { } picked)
        {
            return null;
        }

        var evidence = picked.Evidence.Prepend(new Evidence("llm-model", suggestion.ServedModel)).ToList();
        var provenance = new Provenance(ProvenanceKind.LlmSuggested, Math.Clamp(picked.Confidence, 0, 1), evidence, picked.Rationale);
        return new Suggestion($"{step}:{targetId}:llm", step, targetId, picked.Value, provenance);
    }
}
