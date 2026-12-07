using System.Text.Json;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Querying;

namespace TablesToMeaning.Application.Querying;

/// <summary>What the model is given to answer a question.</summary>
public enum QueryCondition
{
    /// <summary>The relevant part of the ontology: concepts, mappings, relationships, paths, metrics, values and notes.</summary>
    Ontology,

    /// <summary>Only the database's CREATE TABLE statements (the ablation).</summary>
    SchemaOnly,
}

/// <summary>Kinds of ontology elements a question can mention.</summary>
public enum LinkKind
{
    /// <summary>A concept (class).</summary>
    Concept,

    /// <summary>An attribute (data property).</summary>
    Attribute,

    /// <summary>A relationship (object property).</summary>
    Relationship,

    /// <summary>A certified metric.</summary>
    Metric,

    /// <summary>A class defined by a value (<c>owl:hasValue</c>).</summary>
    ValueClass,

    /// <summary>A value of a small list (an enumeration member).</summary>
    Value,
}

/// <summary>A phrase of the question linked to an ontology element.</summary>
/// <param name="Text">The phrase as it appears in the question.</param>
/// <param name="ElementId">The element.</param>
/// <param name="Kind">The element's kind.</param>
/// <param name="Label">The element's label.</param>
public sealed record ConceptLink(string Text, string ElementId, LinkKind Kind, string Label);

/// <summary>A phrase the model could not link.</summary>
/// <param name="Text">The phrase.</param>
/// <param name="Essential">The question cannot be answered without it.</param>
public sealed record UnlinkedTerm(string Text, bool Essential);

/// <summary>One SQL attempt: what the model wrote, what ran after macro expansion, and why it failed.</summary>
/// <param name="SqlTemplate">The model's query (may contain metric macros).</param>
/// <param name="Sql">The query that ran; null when the macros could not be expanded.</param>
/// <param name="Error">Why it failed (macro or guard message); null when it ran.</param>
/// <param name="ErrorCode">A guard refusal as a code and parameters, for the UI; null for other problems and older traces.</param>
public sealed record QueryAttempt(string SqlTemplate, string? Sql, string? Error, Errors.UserError? ErrorCode = null);

/// <summary>The rows a query returned.</summary>
/// <param name="Columns">Column names.</param>
/// <param name="Rows">Rows (at most the guard's row limit).</param>
/// <param name="Truncated">More rows existed.</param>
public sealed record QueryRows(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, bool Truncated)
{
    /// <summary>Returns the rows as a comparable result table (values read back from JSON become numbers, text or null again).</summary>
    /// <returns>The table.</returns>
    public ResultTable ToTable() => new(Columns, [.. Rows.Select(row => (IReadOnlyList<object?>)[.. row.Select(Plain)])]);

    private static object? Plain(object? value) => value is JsonElement element
        ? element.ValueKind switch
        {
            JsonValueKind.Number when element.TryGetInt64(out var integer) => integer,
            JsonValueKind.Number => element.GetDouble(),
            JsonValueKind.String => element.GetString(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => element.GetRawText(),
        }
        : value;
}

/// <summary>How a question ended.</summary>
public enum QueryOutcome
{
    /// <summary>A query ran and returned rows.</summary>
    Answered,

    /// <summary>The ontology does not cover the question; no SQL was generated.</summary>
    NotCovered,

    /// <summary>No query ran successfully within the repair rounds.</summary>
    Failed,

    /// <summary>The model declined to answer.</summary>
    Declined,
}

/// <summary>The definition of an ontology element a trace relied on, as a hash, to tell when the ontology changed.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Hash">Hash of the parts of its definition that matter for a query.</param>
public sealed record ElementFingerprint(string Id, string Hash);

/// <summary>Model calls behind a trace.</summary>
/// <param name="Provider">Provider.</param>
/// <param name="Model">Requested model.</param>
/// <param name="ServedModels">Models that answered.</param>
/// <param name="InputTokens">Input tokens.</param>
/// <param name="OutputTokens">Output tokens.</param>
/// <param name="Calls">Model calls.</param>
/// <param name="PromptVersion">Prompt version.</param>
public sealed record QueryUsage(string Provider, string Model, IReadOnlyList<string> ServedModels, long InputTokens, long OutputTokens, int Calls, string PromptVersion);

/// <summary>Everything that happened between a question and its answer, shown as the query trace.</summary>
/// <param name="Question">The question.</param>
/// <param name="Condition">What the model was given.</param>
/// <param name="Links">Phrases linked to ontology elements (ontology condition only).</param>
/// <param name="Unlinked">Phrases the model could not link.</param>
/// <param name="Paths">Planned paths between the linked concepts.</param>
/// <param name="Attempts">SQL attempts in order (the last one is the answer when it ran).</param>
/// <param name="SqlTemplate">The final query as the model wrote it.</param>
/// <param name="Sql">The final query that ran.</param>
/// <param name="MetricIds">Metrics the final query used through macros.</param>
/// <param name="Explanation">The model's one-paragraph explanation.</param>
/// <param name="Result">The rows; null when no query ran.</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="Message">A user-safe message for outcomes other than <see cref="QueryOutcome.Answered"/>.</param>
/// <param name="Elements">Ontology elements the trace relied on.</param>
/// <param name="Usage">Model calls (null for traces computed without a model).</param>
public sealed record QueryTrace(
    string Question,
    QueryCondition Condition,
    IReadOnlyList<ConceptLink> Links,
    IReadOnlyList<UnlinkedTerm> Unlinked,
    IReadOnlyList<QueryPath> Paths,
    IReadOnlyList<QueryAttempt> Attempts,
    string? SqlTemplate,
    string? Sql,
    IReadOnlyList<string> MetricIds,
    string? Explanation,
    QueryRows? Result,
    QueryOutcome Outcome,
    string? Message,
    IReadOnlyList<ElementFingerprint> Elements,
    QueryUsage? Usage);

/// <summary>What the model is expected to do with a question.</summary>
public enum QuestionExpectation
{
    /// <summary>Answer it; the gold query defines the right result.</summary>
    Answer,

    /// <summary>Refuse it: the ontology does not cover it.</summary>
    Refuse,
}

/// <summary>A ready-made question of a sample (<c>questions.json</c>).</summary>
/// <param name="Id">Question id.</param>
/// <param name="Question">The question.</param>
/// <param name="Expect">Answer or refuse.</param>
/// <param name="GoldSql">The gold query (null for questions to refuse).</param>
/// <param name="Uses">The ontology elements the question tests, in words.</param>
/// <param name="Note">Why the question is there.</param>
/// <param name="Round">1 for the first set; 2 for questions added after the first measurement.</param>
/// <param name="Prediction">The outcome predicted before the question ran (round 2): which condition answers it better.</param>
/// <param name="PredictionReason">Why.</param>
public sealed record SampleQuestion(
    string Id,
    string Question,
    QuestionExpectation Expect,
    string? GoldSql,
    string? Uses,
    string? Note,
    int Round = 1,
    QueryPrediction? Prediction = null,
    string? PredictionReason = null);

/// <summary>Which condition a question was predicted to favor, before it ran.</summary>
public enum QueryPrediction
{
    /// <summary>The ontology condition answers it and schema-only does not.</summary>
    OntologyWins,

    /// <summary>Both answer it the same way.</summary>
    NoDifference,

    /// <summary>Schema-only answers it and the ontology condition does not.</summary>
    SchemaWins,
}

/// <summary>One decision to change.</summary>
/// <param name="Step">The step.</param>
/// <param name="TargetId">The item.</param>
/// <param name="Value">The new answer.</param>
public sealed record DecisionChange(GuidedStepKind Step, string TargetId, DecisionValue Value);

/// <summary>A prepared Break it change of a sample, with the questions it affects.</summary>
/// <param name="Id">Scenario id.</param>
/// <param name="Title">Short title.</param>
/// <param name="Description">What changes.</param>
/// <param name="QuestionIds">Questions to run again.</param>
/// <param name="Changes">The decisions to change.</param>
public sealed record BreakScenario(string Id, string Title, string Description, IReadOnlyList<string> QuestionIds, IReadOnlyList<DecisionChange> Changes);

/// <summary>The ready-made questions and Break it scenarios of a sample.</summary>
/// <param name="Questions">Questions.</param>
/// <param name="Scenarios">Scenarios.</param>
public sealed record SampleQuestions(IReadOnlyList<SampleQuestion> Questions, IReadOnlyList<BreakScenario> Scenarios)
{
    /// <summary>Finds a question.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The question, or <see langword="null"/>.</returns>
    public SampleQuestion? Find(string id) => Questions.FirstOrDefault(question => question.Id == id);

    /// <summary>Finds a scenario.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The scenario, or <see langword="null"/>.</returns>
    public BreakScenario? FindScenario(string id) => Scenarios.FirstOrDefault(scenario => scenario.Id == id);
}

/// <summary>Both traces of a ready-made question, computed once with the walkthrough's ontology.</summary>
/// <param name="QuestionId">The question.</param>
/// <param name="Ontology">With the ontology.</param>
/// <param name="SchemaOnly">With the CREATE TABLE statements only.</param>
public sealed record PrecomputedQuestion(string QuestionId, QueryTrace Ontology, QueryTrace SchemaOnly);

/// <summary>A question's trace after a Break it scenario, computed once.</summary>
/// <param name="ScenarioId">The scenario.</param>
/// <param name="QuestionId">The question.</param>
/// <param name="Trace">The trace with the changed ontology.</param>
public sealed record PrecomputedScenario(string ScenarioId, string QuestionId, QueryTrace Trace);

/// <summary>The precomputed traces the Explore path shows without calling a model (<c>precomputed/queries.json</c>).</summary>
/// <param name="PromptVersion">Prompt version.</param>
/// <param name="Model">The model that produced them.</param>
/// <param name="DatabaseChecksum">Checksum of the sample database.</param>
/// <param name="GeneratedAt">When.</param>
/// <param name="Questions">Question traces.</param>
/// <param name="Scenarios">Scenario traces.</param>
public sealed record PrecomputedQueries(
    string PromptVersion,
    string Model,
    string DatabaseChecksum,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<PrecomputedQuestion> Questions,
    IReadOnlyList<PrecomputedScenario> Scenarios)
{
    /// <summary>Finds a question's traces.</summary>
    /// <param name="questionId">The question.</param>
    /// <returns>The traces, or <see langword="null"/>.</returns>
    public PrecomputedQuestion? Find(string questionId) => Questions.FirstOrDefault(question => question.QuestionId == questionId);
}

/// <summary>One evaluation run of a question (<c>precomputed/evaluation/queries.{model}.json</c>).</summary>
/// <param name="QuestionId">The question.</param>
/// <param name="Repeat">Repeat number, from 1.</param>
/// <param name="Condition">Condition.</param>
/// <param name="Trace">The trace.</param>
public sealed record QueryEvaluationItem(string QuestionId, int Repeat, QueryCondition Condition, QueryTrace Trace);

/// <summary>All evaluation runs of one model on one sample.</summary>
/// <param name="PromptVersion">Prompt version.</param>
/// <param name="Model">Requested model.</param>
/// <param name="DatabaseChecksum">Checksum of the sample database.</param>
/// <param name="Repeats">Runs per question and condition.</param>
/// <param name="GeneratedAt">When.</param>
/// <param name="Items">Runs.</param>
public sealed record QueryEvaluationRun(string PromptVersion, string Model, string DatabaseChecksum, int Repeats, DateTimeOffset GeneratedAt, IReadOnlyList<QueryEvaluationItem> Items);
