using OntologyPlayground.Domain.Metrics;
using OntologyPlayground.Domain.Schema;

namespace OntologyPlayground.Domain.Guided;

/// <summary>How a later decision is affected by a change in an earlier step.</summary>
public enum ImpactKind
{
    /// <summary>The decision may no longer be right; the user should look at it again.</summary>
    Review,

    /// <summary>The decision still holds; names or IRIs that depend on it were updated automatically.</summary>
    Updated,

    /// <summary>The item no longer exists; its decision was removed.</summary>
    Dropped,

    /// <summary>A new item appeared and needs an answer.</summary>
    Added,
}

/// <summary>Why a later decision is affected (the UI words it from the resources).</summary>
public enum ImpactReason
{
    /// <summary>A table it depends on was classified differently.</summary>
    RoleChanged,

    /// <summary>A concept it refers to was renamed.</summary>
    LabelChanged,

    /// <summary>The metric no longer computes with the new decisions.</summary>
    MetricInvalid,

    /// <summary>The item it belonged to is gone.</summary>
    TargetRemoved,

    /// <summary>The change created this item.</summary>
    NewItem,
}

/// <summary>A mark on a later item after a decision in a completed step changed.</summary>
/// <param name="Step">The affected item's step.</param>
/// <param name="TargetId">The affected item.</param>
/// <param name="Kind">How it is affected.</param>
/// <param name="Reason">Why.</param>
/// <param name="CauseStep">The step of the change.</param>
/// <param name="CauseTargetId">The item that changed.</param>
public sealed record ImpactMark(GuidedStepKind Step, string TargetId, ImpactKind Kind, ImpactReason Reason, GuidedStepKind CauseStep, string CauseTargetId);

/// <summary>
/// Applies a changed decision and works out what it does to the decisions of later steps: items that disappear lose
/// their decision, new items are added without one, and decisions that depend on the change are marked for review (a
/// different table role, a metric that no longer computes) or as updated (a renamed concept). Earlier marks stay until
/// the user answers or dismisses them; the changed item's own mark is cleared.
/// </summary>
public static class DecisionImpact
{
    /// <summary>Applies the change.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="before">The state before the change.</param>
    /// <param name="changed">The new decision.</param>
    /// <returns>The new state (with its marks) and the marks this change caused.</returns>
    public static (GuidedSessionState State, IReadOnlyList<ImpactMark> Marks) Apply(SchemaModel schema, GuidedSessionState before, Decision changed)
    {
        var after = before.WithDecision(changed).WithoutMark(changed.Step, changed.TargetId);
        var marks = new List<ImpactMark>();
        foreach (var step in GuidedSessionState.DecisionSteps.Where(step => step > changed.Step))
        {
            var beforeItems = Targets(step, schema, before);
            var afterItems = GuidedItemCatalog.ItemsFor(step, schema, after);
            foreach (var decision in after.Decisions.Where(decision => decision.Step == step && afterItems.All(item => item.TargetId != decision.TargetId)).ToList())
            {
                after = after with { Decisions = [.. after.Decisions.Where(existing => existing != decision)] };
                marks.Add(Mark(decision.Step, decision.TargetId, ImpactKind.Dropped, ImpactReason.TargetRemoved, changed));
            }

            foreach (var item in afterItems)
            {
                var mark = beforeItems.Contains(item.TargetId)
                    ? Dependency(schema, before, after, changed, step, item)
                    : Mark(step, item.TargetId, ImpactKind.Added, ImpactReason.NewItem, changed);
                if (mark is not null)
                {
                    marks.Add(mark);
                }
            }
        }

        var kept = (after.Marks ?? []).Where(existing => !marks.Any(mark => mark.Step == existing.Step && mark.TargetId == existing.TargetId));
        return (after with { Marks = [.. kept, .. marks] }, marks);
    }

    private static HashSet<string> Targets(GuidedStepKind step, SchemaModel schema, GuidedSessionState state) =>
        GuidedItemCatalog.ItemsFor(step, schema, state).Select(item => item.TargetId).ToHashSet(StringComparer.Ordinal);

    /// <summary>The mark for an item that exists before and after the change, or null when it does not depend on it.</summary>
    private static ImpactMark? Dependency(SchemaModel schema, GuidedSessionState before, GuidedSessionState after, Decision changed, GuidedStepKind step, GuidedItem item)
    {
        if (after.Find(step, item.TargetId) is not { } decision)
        {
            return null;
        }

        if (decision.Value.Metric is { } metric && Computes(schema, before, metric) && !Computes(schema, after, metric))
        {
            return Mark(step, item.TargetId, ImpactKind.Review, ImpactReason.MetricInvalid, changed);
        }

        return TablesOf(item, decision).Contains(changed.TargetId) ? ChangeMark(before, after, changed, step, item.TargetId) : null;
    }

    /// <summary>The mark for an item that depends on the changed table: review after a role change, updated after a rename.</summary>
    private static ImpactMark? ChangeMark(GuidedSessionState before, GuidedSessionState after, Decision changed, GuidedStepKind step, string targetId) =>
        changed.Step switch
        {
            GuidedStepKind.ClassifyTables when before.RoleOf(changed.TargetId) != after.RoleOf(changed.TargetId) =>
                Mark(step, targetId, ImpactKind.Review, ImpactReason.RoleChanged, changed),
            GuidedStepKind.NameConcepts when !string.Equals(before.NameOf(changed.TargetId)?.Label, after.NameOf(changed.TargetId)?.Label, StringComparison.Ordinal) =>
                Mark(step, targetId, ImpactKind.Updated, ImpactReason.LabelChanged, changed),
            _ => null,
        };

    /// <summary>The tables an item's decision depends on.</summary>
    private static HashSet<string> TablesOf(GuidedItem item, Decision decision)
    {
        var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (item.Table is { } table)
        {
            tables.Add(table.Name);
        }

        if (item.ForeignKey is { } foreignKey)
        {
            tables.Add(foreignKey.FromTable);
            tables.Add(foreignKey.ToTable);
        }

        tables.UnionWith(item.LinkKeys.Select(key => key.ToTable));
        if (decision.Value.Metric is { } metric)
        {
            tables.Add(metric.Grain.Trim());
            tables.UnionWith(MetricReferences.Tables(metric.Expression));
        }

        return tables;
    }

    private static bool Computes(SchemaModel schema, GuidedSessionState state, MetricValue metric) =>
        MetricQueryBuilder.Build(schema, state, metric.Grain, metric.Expression).Error is null;

    private static ImpactMark Mark(GuidedStepKind step, string targetId, ImpactKind kind, ImpactReason reason, Decision cause) =>
        new(step, targetId, kind, reason, cause.Step, cause.TargetId);
}
