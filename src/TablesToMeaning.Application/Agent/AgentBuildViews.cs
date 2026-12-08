using TablesToMeaning.Application.Guided;
using TablesToMeaning.Domain.Guided;

namespace TablesToMeaning.Application.Agent;

/// <summary>Turns the guided flow's item views into what the build tools return.</summary>
internal static class AgentBuildViews
{
    /// <summary>One item with its facts, its decision and the rules' suggestion.</summary>
    /// <param name="item">The item view.</param>
    /// <param name="rule">The rules' suggestion for it.</param>
    /// <returns>The item for the assistant.</returns>
    public static AgentBuildItem Item(StepItemView item, Suggestion rule) => new(
        item.TargetId,
        AgentDecisionMapper.Camel(item.Kind),
        item.Status != ItemStatus.Pending,
        item.ByAssistant,
        item.Answer is null ? null : AgentDecisionMapper.ToAgent(item.Answer),
        new AgentSuggestion(AgentDecisionMapper.ToAgent(rule.ProposedValue), rule.Rule, [.. rule.Provenance.Evidence.Select(evidence => evidence.Description).Where(text => text.Length > 0)]),
        item.Table is { } table ? Table(table) : null,
        item.Relationship is { } relationship ? Relationship(relationship) : null,
        item.Metric is { } metric ? Metric(metric) : null);

    private static AgentTableFacts Table(TableFacts table) => new(
        table.Name,
        table.RowCount,
        [.. table.Columns.Select(column => new AgentColumn(column.Name, column.DeclaredType, column.PrimaryKey, column.ForeignKey))],
        table.Outgoing,
        table.Incoming,
        AgentDecisionMapper.RoleName(table.Role));

    private static AgentRelationshipFacts Relationship(RelationshipFacts relationship) => new(
        relationship.FromTable,
        relationship.ToTable,
        relationship.Columns,
        relationship.FromLabel,
        relationship.ToLabel,
        relationship.Kind == GuidedItemKind.LinkTable,
        relationship.SelfReference,
        relationship.TargetIsEnumeration,
        relationship.Inferred);

    private static AgentMetricFacts Metric(MetricFacts metric)
    {
        var choices = metric.Template is { } template ? [template, .. metric.Choices] : metric.Choices;
        return new AgentMetricFacts(
            [.. choices.Select(choice => AgentDecisionMapper.Metric(choice with { Result = null }))],
            [.. metric.Tables.Select(table => new AgentMetricTable(table.Name, table.Label, table.Columns))]);
    }
}
