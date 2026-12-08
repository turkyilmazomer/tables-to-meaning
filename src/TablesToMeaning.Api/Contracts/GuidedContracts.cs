using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Application.Suggestions;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Api.Contracts;

/// <summary>An answer for one item; set the member that matches the step.</summary>
/// <param name="TargetId">The item.</param>
/// <param name="Role">Step 1: concept, link table or enumeration.</param>
/// <param name="Name">Step 2: label, description, synonyms.</param>
/// <param name="Relationship">Step 3: name, direction, characteristics, chain option, inverse.</param>
/// <param name="Metric">Step 4: label, description, grain, expression, format.</param>
public sealed record DecisionRequest(string TargetId, TableRole? Role, NameValueDto? Name, RelationshipValueDto? Relationship, MetricValueDto? Metric = null)
{
    /// <summary>Converts the request to a domain answer.</summary>
    /// <returns>The answer.</returns>
    public DecisionValue ToValue() => new(Role, Name?.ToValue(), Relationship?.ToValue(), Metric?.ToValue());
}

/// <summary>A step 4 answer.</summary>
/// <param name="Label">Business label.</param>
/// <param name="Description">Optional description.</param>
/// <param name="Grain">The table one row of which is counted once.</param>
/// <param name="Expression">Aggregate SQL expression with <c>Table.Column</c> references.</param>
/// <param name="Format">Display format.</param>
/// <param name="Result">The value on this database (computed by the server; ignored in requests).</param>
public sealed record MetricValueDto(string Label, string? Description, string Grain, string Expression, MetricFormat Format, double? Result = null)
{
    /// <summary>Maps a domain value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The DTO.</returns>
    public static MetricValueDto From(MetricValue value) => new(value.Label, value.Description, value.Grain, value.Expression, value.Format, value.Result);

    /// <summary>Converts to the domain value (the result is always computed by the server).</summary>
    /// <returns>The value.</returns>
    public MetricValue ToValue() => new(Label ?? string.Empty, Description, Grain ?? string.Empty, Expression ?? string.Empty, Format);
}

/// <summary>A step 2 answer.</summary>
/// <param name="Label">Business label.</param>
/// <param name="Description">Optional description.</param>
/// <param name="Synonyms">Synonyms.</param>
/// <param name="ColumnLabels">Readable column labels to use as attribute labels (optional).</param>
public sealed record NameValueDto(string Label, string? Description, IReadOnlyList<string>? Synonyms, IReadOnlyDictionary<string, string>? ColumnLabels = null)
{
    /// <summary>Maps a domain value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The DTO.</returns>
    public static NameValueDto From(NameValue value) => new(value.Label, value.Description, value.Synonyms, value.ColumnLabels);

    /// <summary>Converts to the domain value.</summary>
    /// <returns>The value.</returns>
    public NameValue ToValue() => new(Label, Description, Synonyms ?? [], ColumnLabels is { Count: > 0 } ? ColumnLabels : null);
}

/// <summary>A step 3 answer.</summary>
/// <param name="Name">Relationship name.</param>
/// <param name="Direction">Direction.</param>
/// <param name="Characteristics">OWL characteristics.</param>
/// <param name="InferChain">Also infer the indirect chain.</param>
/// <param name="Inverse">Optional inverse name.</param>
/// <param name="DefineValueClasses">Also define one class per value of the target enumeration.</param>
public sealed record RelationshipValueDto(
    string Name,
    RelationshipDirection Direction,
    IReadOnlyList<PropertyCharacteristic>? Characteristics,
    bool InferChain,
    string? Inverse,
    bool DefineValueClasses = false)
{
    /// <summary>Maps a domain value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The DTO.</returns>
    public static RelationshipValueDto From(RelationshipValue value) =>
        new(value.Name, value.Direction, value.Characteristics, value.InferChain, value.Inverse, value.DefineValueClasses);

    /// <summary>Converts to the domain value.</summary>
    /// <returns>The value.</returns>
    public RelationshipValue ToValue() => new(Name, Direction, Characteristics ?? [], InferChain, Inverse, DefineValueClasses);
}

/// <summary>An answer as returned to the client (exactly one member is set).</summary>
/// <param name="Role">Step 1 answer.</param>
/// <param name="Name">Step 2 answer.</param>
/// <param name="Relationship">Step 3 answer.</param>
/// <param name="Metric">Step 4 answer.</param>
public sealed record DecisionValueDto(TableRole? Role, NameValueDto? Name, RelationshipValueDto? Relationship, MetricValueDto? Metric)
{
    /// <summary>Maps a domain value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The DTO.</returns>
    public static DecisionValueDto From(DecisionValue value) => new(
        value.Role,
        value.Name is null ? null : NameValueDto.From(value.Name),
        value.Relationship is null ? null : RelationshipValueDto.From(value.Relationship),
        value.Metric is null ? null : MetricValueDto.From(value.Metric));
}

/// <summary>What a client needs to resume a session.</summary>
/// <param name="SessionId">Session identifier.</param>
/// <param name="SampleId">Sample, if any.</param>
/// <param name="PipelineStatus">Pipeline status.</param>
/// <param name="HasWalkthrough">Explore path.</param>
/// <param name="CurrentStep">Current guided step.</param>
/// <param name="Steps">Step bar.</param>
public sealed record SessionOverviewDto(
    string SessionId,
    string? SampleId,
    SessionStatus PipelineStatus,
    bool HasWalkthrough,
    GuidedStepKind? CurrentStep,
    IReadOnlyList<StepSummaryDto> Steps)
{
    /// <summary>Maps an overview.</summary>
    /// <param name="overview">The overview.</param>
    /// <returns>The DTO.</returns>
    public static SessionOverviewDto From(SessionOverview overview) => new(
        overview.SessionId,
        overview.SampleId,
        overview.PipelineStatus,
        overview.HasWalkthrough,
        overview.CurrentStep,
        [.. overview.Steps.Select(step => new StepSummaryDto(step.Step, step.Status))]);
}

/// <summary>A step in the step bar.</summary>
/// <param name="Step">The step.</param>
/// <param name="Status">Its status.</param>
public sealed record StepSummaryDto(GuidedStepKind Step, StepStatus Status);

/// <summary>A step with its items.</summary>
/// <param name="Step">The step.</param>
/// <param name="Status">Status.</param>
/// <param name="Intro">Walkthrough introduction.</param>
/// <param name="Counter">Score.</param>
/// <param name="Items">Items.</param>
public sealed record StepViewDto(GuidedStepKind Step, StepStatus Status, string? Intro, StepCounterDto Counter, IReadOnlyList<StepItemDto> Items)
{
    /// <summary>Maps a step view.</summary>
    /// <param name="view">The view.</param>
    /// <returns>The DTO.</returns>
    public static StepViewDto From(StepView view) => new(
        view.Step,
        view.Status,
        view.Intro,
        StepCounterDto.From(view.Counter),
        [.. view.Items.Select(StepItemDto.From)]);
}

/// <summary>Score of a step.</summary>
/// <param name="Basis">Walkthrough or suggestion.</param>
/// <param name="Matched">Matched first answers.</param>
/// <param name="Compared">Comparable first answers.</param>
/// <param name="Skipped">Skipped items.</param>
/// <param name="Answered">Answered items.</param>
/// <param name="Total">All items.</param>
public sealed record StepCounterDto(CounterBasis Basis, int Matched, int Compared, int Skipped, int Answered, int Total)
{
    /// <summary>Maps a counter.</summary>
    /// <param name="counter">The counter.</param>
    /// <returns>The DTO.</returns>
    public static StepCounterDto From(StepCounter counter) =>
        new(counter.Basis, counter.Matched, counter.Compared, counter.Skipped, counter.Answered, counter.Total);
}

/// <summary>One item of a step.</summary>
/// <param name="TargetId">Item identifier.</param>
/// <param name="Kind">Item kind.</param>
/// <param name="Status">Pending, decided or skipped.</param>
/// <param name="Table">Table facts.</param>
/// <param name="Relationship">Relationship facts.</param>
/// <param name="Answer">Current answer.</param>
/// <param name="FirstAnswerMatched">Whether the scored first answer matched.</param>
/// <param name="Reveal">Suggestion and notes (only once answered or skipped).</param>
/// <param name="Metric">Metric facts (step 4).</param>
/// <param name="Mark">How a change in an earlier step affected this item.</param>
/// <param name="Impact">After a change in a completed step: what it did to later items.</param>
/// <param name="ByAssistant">The current decision was made by the user's AI assistant.</param>
public sealed record StepItemDto(
    string TargetId,
    GuidedItemKind Kind,
    ItemStatus Status,
    TableFactsDto? Table,
    RelationshipFactsDto? Relationship,
    DecisionValueDto? Answer,
    bool? FirstAnswerMatched,
    ItemRevealDto? Reveal,
    MetricFactsDto? Metric,
    ImpactMark? Mark = null,
    IReadOnlyList<ImpactMark>? Impact = null,
    bool ByAssistant = false)
{
    /// <summary>Maps an item view.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The DTO.</returns>
    public static StepItemDto From(StepItemView item) => new(
        item.TargetId,
        item.Kind,
        item.Status,
        item.Table is null ? null : TableFactsDto.From(item.Table),
        item.Relationship is null ? null : RelationshipFactsDto.From(item.Relationship),
        item.Answer is null ? null : DecisionValueDto.From(item.Answer),
        item.FirstAnswerMatched,
        item.Reveal is null ? null : ItemRevealDto.From(item.Reveal),
        item.Metric is null ? null : MetricFactsDto.From(item.Metric),
        item.Mark,
        item.Impact,
        item.ByAssistant);
}

/// <summary>What a metric card shows before the answer.</summary>
/// <param name="Custom">The user added this metric (not scored).</param>
/// <param name="Template">The rule's definition to confirm or edit (Build path).</param>
/// <param name="Choices">Definitions to choose from (Explore; values hidden).</param>
/// <param name="Tables">Tables and columns for the editor.</param>
public sealed record MetricFactsDto(bool Custom, MetricValueDto? Template, IReadOnlyList<MetricValueDto> Choices, IReadOnlyList<MetricTableDto> Tables)
{
    /// <summary>Maps metric facts.</summary>
    /// <param name="facts">The facts.</param>
    /// <returns>The DTO.</returns>
    public static MetricFactsDto From(MetricFacts facts) => new(
        facts.Custom,
        facts.Template is null ? null : MetricValueDto.From(facts.Template),
        [.. facts.Choices.Select(MetricValueDto.From)],
        [.. facts.Tables.Select(table => new MetricTableDto(table.Name, table.Label, table.Columns))]);
}

/// <summary>A table the metric editor offers.</summary>
/// <param name="Name">Table name.</param>
/// <param name="Label">Concept label.</param>
/// <param name="Columns">Columns.</param>
public sealed record MetricTableDto(string Name, string Label, IReadOnlyList<string> Columns);

/// <summary>Request to compute a metric definition without saving it.</summary>
/// <param name="Grain">The grain table.</param>
/// <param name="Expression">The expression.</param>
public sealed record MetricCheckRequest(string Grain, string Expression);

/// <summary>The value of a metric definition, or why there is none.</summary>
/// <param name="Value">The value.</param>
/// <param name="Sql">The query that ran, with the derived joins.</param>
/// <param name="Error">A user-safe reason when there is no value.</param>
/// <param name="Code">The error's code, for the UI's resources; null when it has none.</param>
/// <param name="Parameters">The error code's parameters.</param>
public sealed record MetricCheckDto(double? Value, string? Sql, string? Error, string? Code = null, IReadOnlyDictionary<string, string>? Parameters = null)
{
    /// <summary>Maps a check.</summary>
    /// <param name="check">The check.</param>
    /// <returns>The DTO.</returns>
    public static MetricCheckDto From(MetricCheck check) => new(check.Value, check.Sql, check.Error, check.ErrorCode?.Code, check.ErrorCode?.Parameters);
}

/// <summary>Facts about a table.</summary>
/// <param name="Name">Table name.</param>
/// <param name="RowCount">Rows.</param>
/// <param name="Columns">Columns.</param>
/// <param name="Outgoing">Outgoing foreign keys.</param>
/// <param name="Incoming">Incoming foreign keys.</param>
/// <param name="Role">Role decided in step 1.</param>
public sealed record TableFactsDto(
    string Name,
    long RowCount,
    IReadOnlyList<ColumnFactsDto> Columns,
    IReadOnlyList<string> Outgoing,
    IReadOnlyList<string> Incoming,
    TableRole Role)
{
    /// <summary>Maps table facts.</summary>
    /// <param name="facts">The facts.</param>
    /// <returns>The DTO.</returns>
    public static TableFactsDto From(TableFacts facts) => new(
        facts.Name,
        facts.RowCount,
        [.. facts.Columns.Select(column => new ColumnFactsDto(column.Name, column.DeclaredType, column.PrimaryKey, column.ForeignKey))],
        facts.Outgoing,
        facts.Incoming,
        facts.Role);
}

/// <summary>A column.</summary>
/// <param name="Name">Name.</param>
/// <param name="DeclaredType">Declared type.</param>
/// <param name="PrimaryKey">Part of the primary key.</param>
/// <param name="ForeignKey">Part of a foreign key.</param>
public sealed record ColumnFactsDto(string Name, string DeclaredType, bool PrimaryKey, bool ForeignKey);

/// <summary>Facts about a relationship item.</summary>
/// <param name="Kind">Foreign key or link table.</param>
/// <param name="FromTable">Source table.</param>
/// <param name="ToTable">Target table.</param>
/// <param name="Columns">Key columns.</param>
/// <param name="FromLabel">Source label.</param>
/// <param name="ToLabel">Target label.</param>
/// <param name="SelfReference">Same table.</param>
/// <param name="TargetIsEnumeration">Target is an enumeration.</param>
/// <param name="Inferred">Inferred foreign key.</param>
public sealed record RelationshipFactsDto(
    GuidedItemKind Kind,
    string FromTable,
    string ToTable,
    IReadOnlyList<string> Columns,
    string FromLabel,
    string ToLabel,
    bool SelfReference,
    bool TargetIsEnumeration,
    bool Inferred)
{
    /// <summary>Maps relationship facts.</summary>
    /// <param name="facts">The facts.</param>
    /// <returns>The DTO.</returns>
    public static RelationshipFactsDto From(RelationshipFacts facts) => new(
        facts.Kind,
        facts.FromTable,
        facts.ToTable,
        facts.Columns,
        facts.FromLabel,
        facts.ToLabel,
        facts.SelfReference,
        facts.TargetIsEnumeration,
        facts.Inferred);
}

/// <summary>Suggestions, notes and warnings for an answered or skipped item.</summary>
/// <param name="Suggestion">Our rule-based suggestion.</param>
/// <param name="SuggestionMatch">Answer vs rule suggestion.</param>
/// <param name="Walkthrough">Walkthrough note (Explore path).</param>
/// <param name="Warnings">Consequences of the answer.</param>
/// <param name="LlmSuggestion">The AI suggestion, when one exists.</param>
/// <param name="LlmMatch">Answer vs AI suggestion.</param>
/// <param name="AppliedSource">Which suggestion "show suggestion" and Auto mode apply.</param>
public sealed record ItemRevealDto(
    SuggestionDto Suggestion,
    MatchResultDto SuggestionMatch,
    WalkthroughNoteDto? Walkthrough,
    IReadOnlyList<ItemWarningDto> Warnings,
    SuggestionDto? LlmSuggestion,
    MatchResultDto? LlmMatch,
    SuggestionSource AppliedSource)
{
    /// <summary>Maps a reveal.</summary>
    /// <param name="reveal">The reveal.</param>
    /// <returns>The DTO.</returns>
    public static ItemRevealDto From(ItemReveal reveal) => new(
        SuggestionDto.From(reveal.Suggestion),
        MatchResultDto.From(reveal.SuggestionMatch),
        reveal.Walkthrough is null ? null : WalkthroughNoteDto.From(reveal.Walkthrough),
        [.. reveal.Warnings.Select(warning => new ItemWarningDto(warning.Kind, warning.Columns))],
        reveal.LlmSuggestion is null ? null : SuggestionDto.From(reveal.LlmSuggestion),
        reveal.LlmMatch is null ? null : MatchResultDto.From(reveal.LlmMatch),
        reveal.AppliedSource);
}

/// <summary>A rule-based suggestion.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Step">Step.</param>
/// <param name="TargetId">Item.</param>
/// <param name="ProposedValue">Proposed answer.</param>
/// <param name="Provenance">Provenance (first evidence names the rule).</param>
/// <param name="Rule">Rule identifier.</param>
public sealed record SuggestionDto(string Id, GuidedStepKind Step, string TargetId, DecisionValueDto ProposedValue, ProvenanceDto Provenance, string Rule)
{
    /// <summary>Maps a suggestion.</summary>
    /// <param name="suggestion">The suggestion.</param>
    /// <returns>The DTO.</returns>
    public static SuggestionDto From(Suggestion suggestion) => new(
        suggestion.Id,
        suggestion.Step,
        suggestion.TargetId,
        DecisionValueDto.From(suggestion.ProposedValue),
        ProvenanceDto.From(suggestion.Provenance),
        suggestion.Rule);
}

/// <summary>Result of comparing an answer.</summary>
/// <param name="IsMatch">All fields match.</param>
/// <param name="Fields">Per-field results.</param>
public sealed record MatchResultDto(bool IsMatch, IReadOnlyList<FieldMatchDto> Fields)
{
    /// <summary>Maps a match result.</summary>
    /// <param name="match">The result.</param>
    /// <returns>The DTO.</returns>
    public static MatchResultDto From(MatchResult match) =>
        new(match.IsMatch, [.. match.Fields.Select(field => new FieldMatchDto(field.Field, field.Matched, field.Missing, field.Unexpected))]);
}

/// <summary>Result for one field.</summary>
/// <param name="Field">Field.</param>
/// <param name="Matched">Matches.</param>
/// <param name="Missing">Expected tokens the answer lacks.</param>
/// <param name="Unexpected">Tokens that were not expected.</param>
public sealed record FieldMatchDto(DecisionField Field, bool Matched, IReadOnlyList<string> Missing, IReadOnlyList<string> Unexpected);

/// <summary>The walkthrough part of a revealed item.</summary>
/// <param name="Available">False when there is no note because an earlier choice differs.</param>
/// <param name="Expected">Expected answer.</param>
/// <param name="Explanation">Explanation.</param>
/// <param name="Match">Answer vs walkthrough.</param>
/// <param name="Assumptions">Assumptions the user's choices do not satisfy.</param>
public sealed record WalkthroughNoteDto(
    bool Available,
    DecisionValueDto? Expected,
    string? Explanation,
    MatchResultDto? Match,
    IReadOnlyList<AssumptionNoteDto> Assumptions)
{
    /// <summary>Maps a walkthrough note.</summary>
    /// <param name="note">The note.</param>
    /// <returns>The DTO.</returns>
    public static WalkthroughNoteDto From(WalkthroughNote note) => new(
        note.Available,
        note.Expected is null ? null : DecisionValueDto.From(note.Expected),
        note.Explanation,
        note.Match is null ? null : MatchResultDto.From(note.Match),
        [.. note.Assumptions.Select(assumption => new AssumptionNoteDto(assumption.Step, assumption.TargetId, assumption.Expected, assumption.Actual))]);
}

/// <summary>An assumption the user's choices do not satisfy.</summary>
/// <param name="Step">Earlier step.</param>
/// <param name="TargetId">Table.</param>
/// <param name="Expected">Assumed role or label.</param>
/// <param name="Actual">The user's role or label.</param>
public sealed record AssumptionNoteDto(GuidedStepKind Step, string TargetId, string Expected, string Actual);

/// <summary>A warning attached to an answer.</summary>
/// <param name="Kind">Warning kind.</param>
/// <param name="Columns">Affected columns.</param>
public sealed record ItemWarningDto(string Kind, IReadOnlyList<string> Columns);
