using TablesToMeaning.Application.Suggestions;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Application.Guided;

/// <summary>Status of a step for the step bar.</summary>
public enum StepStatus
{
    /// <summary>Completed (read-only).</summary>
    Completed,

    /// <summary>The step being worked on.</summary>
    Current,

    /// <summary>Not reached yet.</summary>
    Locked,

    /// <summary>Not implemented yet (later milestone).</summary>
    Unavailable,
}

/// <summary>Status of an item.</summary>
public enum ItemStatus
{
    /// <summary>No answer yet.</summary>
    Pending,

    /// <summary>The user answered.</summary>
    Decided,

    /// <summary>The user asked for the suggestion first.</summary>
    Skipped,
}

/// <summary>What the counter compares answers with.</summary>
public enum CounterBasis
{
    /// <summary>The walkthrough (Explore path).</summary>
    Walkthrough,

    /// <summary>The suggestion "show suggestion" would apply (Build path, no walkthrough).</summary>
    Suggestion,
}

/// <summary>Score of a step: first answers compared with the walkthrough (Explore) or the rule suggestion (Build).</summary>
/// <param name="Basis">What is compared.</param>
/// <param name="Matched">First answers that matched.</param>
/// <param name="Compared">First answers that could be compared (decided, not skipped, with an expected answer).</param>
/// <param name="Skipped">Items where the suggestion was shown first.</param>
/// <param name="Answered">Items decided or skipped.</param>
/// <param name="Total">Items in the step.</param>
public sealed record StepCounter(CounterBasis Basis, int Matched, int Compared, int Skipped, int Answered, int Total);

/// <summary>A warning attached to an answer.</summary>
/// <param name="Kind">Warning kind (<c>droppedAttributes</c>).</param>
/// <param name="Columns">Affected columns.</param>
public sealed record ItemWarning(string Kind, IReadOnlyList<string> Columns);

/// <summary>An earlier choice an explanation assumes that the user did not make.</summary>
/// <param name="Step">The earlier step.</param>
/// <param name="TargetId">The table.</param>
/// <param name="Expected">The assumed role or label.</param>
/// <param name="Actual">The user's role or label (empty when there is none).</param>
public sealed record AssumptionNote(GuidedStepKind Step, string TargetId, string Expected, string Actual);

/// <summary>The walkthrough part of a revealed item.</summary>
/// <param name="Available">False when the walkthrough has no note for this item because an earlier choice differs.</param>
/// <param name="Expected">The walkthrough's answer.</param>
/// <param name="Explanation">The explanation.</param>
/// <param name="Match">How the current answer compares with the walkthrough.</param>
/// <param name="Assumptions">Assumptions the user's earlier choices do not satisfy.</param>
public sealed record WalkthroughNote(
    bool Available,
    DecisionValue? Expected,
    string? Explanation,
    MatchResult? Match,
    IReadOnlyList<AssumptionNote> Assumptions);

/// <summary>What the card shows after the user answers (or skips).</summary>
/// <param name="Suggestion">Our rule-based suggestion.</param>
/// <param name="SuggestionMatch">How the current answer compares with the rule suggestion.</param>
/// <param name="Walkthrough">The walkthrough note (Explore path only).</param>
/// <param name="Warnings">Consequences of the answer.</param>
/// <param name="LlmSuggestion">The AI suggestion, when one exists.</param>
/// <param name="LlmMatch">How the current answer compares with the AI suggestion.</param>
/// <param name="AppliedSource">Which suggestion "show suggestion" and Auto mode apply.</param>
public sealed record ItemReveal(
    Suggestion Suggestion,
    MatchResult SuggestionMatch,
    WalkthroughNote? Walkthrough,
    IReadOnlyList<ItemWarning> Warnings,
    Suggestion? LlmSuggestion = null,
    MatchResult? LlmMatch = null,
    SuggestionSource AppliedSource = SuggestionSource.Rule);

/// <summary>Facts about a table shown on the card before deciding.</summary>
/// <param name="Name">Table name.</param>
/// <param name="RowCount">Rows.</param>
/// <param name="Columns">Columns.</param>
/// <param name="Outgoing">Foreign keys from this table (<c>column → table</c>).</param>
/// <param name="Incoming">Foreign keys pointing to this table (<c>Table.Column</c>).</param>
/// <param name="Role">Role decided in step 1.</param>
public sealed record TableFacts(
    string Name,
    long RowCount,
    IReadOnlyList<ColumnFacts> Columns,
    IReadOnlyList<string> Outgoing,
    IReadOnlyList<string> Incoming,
    TableRole Role);

/// <summary>A column on the card.</summary>
/// <param name="Name">Name.</param>
/// <param name="DeclaredType">Declared type.</param>
/// <param name="PrimaryKey">Part of the primary key.</param>
/// <param name="ForeignKey">Part of a foreign key.</param>
public sealed record ColumnFacts(string Name, string DeclaredType, bool PrimaryKey, bool ForeignKey);

/// <summary>Facts about a relationship item.</summary>
/// <param name="Kind">Foreign key or link table.</param>
/// <param name="FromTable">Source table (first key target for link tables).</param>
/// <param name="ToTable">Target table (second key target for link tables).</param>
/// <param name="Columns">Foreign key columns, or the link table's key columns.</param>
/// <param name="FromLabel">Current label of the source concept.</param>
/// <param name="ToLabel">Current label of the target concept.</param>
/// <param name="SelfReference">Source and target are the same table.</param>
/// <param name="TargetIsEnumeration">The target is an enumeration.</param>
/// <param name="Inferred">The foreign key was inferred, not declared.</param>
public sealed record RelationshipFacts(
    GuidedItemKind Kind,
    string FromTable,
    string ToTable,
    IReadOnlyList<string> Columns,
    string FromLabel,
    string ToLabel,
    bool SelfReference,
    bool TargetIsEnumeration,
    bool Inferred);

/// <summary>A table the metric editor offers.</summary>
/// <param name="Name">Table name.</param>
/// <param name="Label">Concept label from step 2.</param>
/// <param name="Columns">Column names.</param>
public sealed record MetricTable(string Name, string Label, IReadOnlyList<string> Columns);

/// <summary>What a metric card shows before the answer.</summary>
/// <param name="Custom">The user added this metric (not scored).</param>
/// <param name="Template">The rule's definition to confirm or edit (Build path); null in Explore.</param>
/// <param name="Choices">Definitions to choose from (Explore: the walkthrough's answer and its alternatives, values hidden).</param>
/// <param name="Tables">Tables and columns the editor offers.</param>
public sealed record MetricFacts(bool Custom, MetricValue? Template, IReadOnlyList<MetricValue> Choices, IReadOnlyList<MetricTable> Tables);

/// <summary>One item of a step.</summary>
/// <param name="TargetId">Item identifier.</param>
/// <param name="Kind">Item kind.</param>
/// <param name="Status">Pending, decided or skipped.</param>
/// <param name="Table">Table facts (steps 1–2, link tables).</param>
/// <param name="Relationship">Relationship facts (step 3).</param>
/// <param name="Answer">Current answer, if any.</param>
/// <param name="FirstAnswerMatched">Whether the scored first answer matched (null when not scored).</param>
/// <param name="Reveal">Suggestion and notes; only present once the item is answered or skipped.</param>
/// <param name="Metric">Metric facts (step 4).</param>
/// <param name="Mark">How a change in an earlier step affected this item, until it is answered again or dismissed.</param>
/// <param name="Impact">After a change in a completed step: what it did to later items (only in that response).</param>
/// <param name="ByAssistant">The current decision was made by the user's AI assistant (MCP build tools).</param>
public sealed record StepItemView(
    string TargetId,
    GuidedItemKind Kind,
    ItemStatus Status,
    TableFacts? Table,
    RelationshipFacts? Relationship,
    DecisionValue? Answer,
    bool? FirstAnswerMatched,
    ItemReveal? Reveal,
    MetricFacts? Metric = null,
    ImpactMark? Mark = null,
    IReadOnlyList<ImpactMark>? Impact = null,
    bool ByAssistant = false);

/// <summary>A step with its items.</summary>
/// <param name="Step">The step.</param>
/// <param name="Status">Step status.</param>
/// <param name="Intro">Walkthrough introduction, if any.</param>
/// <param name="Counter">Score.</param>
/// <param name="Items">Items.</param>
public sealed record StepView(GuidedStepKind Step, StepStatus Status, string? Intro, StepCounter Counter, IReadOnlyList<StepItemView> Items);

/// <summary>A step with the rules' suggestion for each item, before any answer (for the assistant's build tools).</summary>
/// <param name="View">The step.</param>
/// <param name="Rules">The rule suggestion by item id.</param>
public sealed record StepSuggestions(StepView View, IReadOnlyDictionary<string, Suggestion> Rules);

/// <summary>Summary of a step for the step bar.</summary>
/// <param name="Step">The step.</param>
/// <param name="Status">Status.</param>
public sealed record StepSummary(GuidedStepKind Step, StepStatus Status);

/// <summary>Everything the client needs to resume a session after a page reload.</summary>
/// <param name="SessionId">Session identifier.</param>
/// <param name="SampleId">Sample, if any.</param>
/// <param name="PipelineStatus">Pipeline status.</param>
/// <param name="HasWalkthrough">Explore path (walkthrough available).</param>
/// <param name="CurrentStep">Current guided step (null before the guided flow starts).</param>
/// <param name="Steps">Step bar.</param>
public sealed record SessionOverview(
    string SessionId,
    string? SampleId,
    Sessions.SessionStatus PipelineStatus,
    bool HasWalkthrough,
    GuidedStepKind? CurrentStep,
    IReadOnlyList<StepSummary> Steps);
