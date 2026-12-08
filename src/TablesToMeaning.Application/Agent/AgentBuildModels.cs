namespace TablesToMeaning.Application.Agent;

/// <summary>
/// A decision as the build tools read and write it: one flat object whose fields depend on the step. Step 1: role.
/// Step 2: label, description, synonyms. Step 3: name, direction, characteristics, inferChain, inverse,
/// defineValueClasses. Step 4: label, description, grain, expression, format (and the computed value when reading).
/// </summary>
/// <param name="Role">Step 1: concept, linkTable or valueList.</param>
/// <param name="Label">Steps 2 and 4: the business name.</param>
/// <param name="Description">Steps 2 and 4: one sentence.</param>
/// <param name="Synonyms">Step 2: other names people use.</param>
/// <param name="Name">Step 3: the relationship's name, a verb phrase read from its source (for example reportsTo).</param>
/// <param name="Direction">Step 3: forward (from the referencing table) or reverse.</param>
/// <param name="Characteristics">Step 3: any of functional, inverseFunctional, transitive, symmetric.</param>
/// <param name="InferChain">Step 3: also add a separate transitive chain property (for a self-reference such as reportsTo).</param>
/// <param name="Inverse">Step 3: a name for the reverse direction.</param>
/// <param name="DefineValueClasses">Step 3, to a short value list: one class per value (owl:hasValue).</param>
/// <param name="Grain">Step 4: the table whose rows the metric counts once each.</param>
/// <param name="Expression">Step 4: an aggregate SQL expression with Table.Column references.</param>
/// <param name="Format">Step 4: number, currency, percent or minutes.</param>
/// <param name="Value">Step 4, when reading: the value on this database, computed by the server.</param>
public sealed record AgentDecision(
    string? Role = null,
    string? Label = null,
    string? Description = null,
    IReadOnlyList<string>? Synonyms = null,
    string? Name = null,
    string? Direction = null,
    IReadOnlyList<string>? Characteristics = null,
    bool? InferChain = null,
    string? Inverse = null,
    bool? DefineValueClasses = null,
    string? Grain = null,
    string? Expression = null,
    string? Format = null,
    double? Value = null);

/// <summary>One step on the build status.</summary>
/// <param name="Step">classifyTables, nameConcepts, defineRelationships, defineMetrics, askQuestions or breakIt.</param>
/// <param name="Status">completed, current, locked or unavailable.</param>
public sealed record AgentBuildStep(string Step, string Status);

/// <summary>Where the build is.</summary>
/// <param name="Steps">The six steps.</param>
/// <param name="CurrentStep">The step to work on, or null when the database is still being read or every decision step is done.</param>
/// <param name="Next">What to call next.</param>
public sealed record AgentBuildStatus(IReadOnlyList<AgentBuildStep> Steps, string? CurrentStep, string Next);

/// <summary>A column of a table.</summary>
/// <param name="Name">Name.</param>
/// <param name="Type">Declared type.</param>
/// <param name="PrimaryKey">Part of the primary key.</param>
/// <param name="ForeignKey">Part of a foreign key.</param>
public sealed record AgentColumn(string Name, string Type, bool PrimaryKey, bool ForeignKey);

/// <summary>What the database says about a table (steps 1 and 2).</summary>
/// <param name="Name">Table name.</param>
/// <param name="Rows">Row count.</param>
/// <param name="Columns">Columns.</param>
/// <param name="References">Foreign keys from this table, as <c>column → table</c>.</param>
/// <param name="ReferencedBy">Foreign keys pointing to it, as <c>Table.Column</c>.</param>
/// <param name="Role">Its role from step 1 (concept, linkTable or valueList).</param>
public sealed record AgentTableFacts(string Name, long Rows, IReadOnlyList<AgentColumn> Columns, IReadOnlyList<string> References, IReadOnlyList<string> ReferencedBy, string Role);

/// <summary>What the database says about a relationship (step 3).</summary>
/// <param name="From">Source table.</param>
/// <param name="To">Target table.</param>
/// <param name="Columns">The foreign key columns, or the link table's key columns.</param>
/// <param name="FromLabel">The source concept's name from step 2.</param>
/// <param name="ToLabel">The target concept's name from step 2.</param>
/// <param name="LinkTable">It comes from a link table (many-to-many).</param>
/// <param name="SelfReference">Source and target are the same table.</param>
/// <param name="ToValueList">The target is a value list.</param>
/// <param name="Inferred">The foreign key was found from the data, not declared.</param>
public sealed record AgentRelationshipFacts(
    string From,
    string To,
    IReadOnlyList<string> Columns,
    string FromLabel,
    string ToLabel,
    bool LinkTable,
    bool SelfReference,
    bool ToValueList,
    bool Inferred);

/// <summary>A table the metric can use.</summary>
/// <param name="Name">Table name.</param>
/// <param name="Label">Concept name.</param>
/// <param name="Columns">Column names.</param>
public sealed record AgentMetricTable(string Name, string Label, IReadOnlyList<string> Columns);

/// <summary>What a metric item offers (step 4).</summary>
/// <param name="Choices">Definitions to choose from (samples: the walkthrough's and its alternatives, without values).</param>
/// <param name="Tables">Tables and columns an expression can use.</param>
public sealed record AgentMetricFacts(IReadOnlyList<AgentDecision> Choices, IReadOnlyList<AgentMetricTable> Tables);

/// <summary>The rules' suggestion for an item, with its reasons.</summary>
/// <param name="Decision">The suggested decision.</param>
/// <param name="Rule">The rule's code (see docs/how-it-works.md#rules).</param>
/// <param name="Reasons">Why, in words.</param>
public sealed record AgentSuggestion(AgentDecision Decision, string Rule, IReadOnlyList<string> Reasons);

/// <summary>One item of a step.</summary>
/// <param name="Id">The item id to pass to submit_decision.</param>
/// <param name="Kind">table, foreignKey, linkTable or metric.</param>
/// <param name="Decided">It has a decision.</param>
/// <param name="ByAssistant">The decision was made by you (the assistant).</param>
/// <param name="Decision">The current decision, if any.</param>
/// <param name="Suggestion">The rules' suggestion.</param>
/// <param name="Table">Table facts (steps 1 and 2).</param>
/// <param name="Relationship">Relationship facts (step 3).</param>
/// <param name="Metric">Metric facts (step 4).</param>
public sealed record AgentBuildItem(
    string Id,
    string Kind,
    bool Decided,
    bool ByAssistant,
    AgentDecision? Decision,
    AgentSuggestion Suggestion,
    AgentTableFacts? Table,
    AgentRelationshipFacts? Relationship,
    AgentMetricFacts? Metric);

/// <summary>A step with its items.</summary>
/// <param name="Step">The step.</param>
/// <param name="Status">completed, current, locked or unavailable.</param>
/// <param name="Task">What to decide in this step.</param>
/// <param name="Items">The items.</param>
/// <param name="Remaining">Items without a decision.</param>
/// <param name="Next">What to call next.</param>
public sealed record AgentBuildStepView(string Step, string Status, string Task, IReadOnlyList<AgentBuildItem> Items, int Remaining, string Next);

/// <summary>A recorded decision.</summary>
/// <param name="Step">The step.</param>
/// <param name="Item">The item.</param>
/// <param name="Decision">The decision as recorded (normalized; for a metric, with its value).</param>
/// <param name="MatchesSuggestion">It is what the rules suggested.</param>
/// <param name="Remaining">Items of the step still without a decision.</param>
/// <param name="Next">What to call next.</param>
public sealed record AgentDecisionResult(string Step, string Item, AgentDecision Decision, bool MatchesSuggestion, int Remaining, string Next);

/// <summary>A metric definition computed without saving it.</summary>
/// <param name="Value">The value on this database.</param>
/// <param name="Sql">The query that computed it.</param>
/// <param name="Error">Why it could not be computed.</param>
public sealed record AgentMetricCheck(double? Value, string? Sql, string? Error);

/// <summary>A completed step.</summary>
/// <param name="Step">The step.</param>
/// <param name="CurrentStep">The step to work on now, if any.</param>
/// <param name="Next">What to call next.</param>
public sealed record AgentStepCompleted(string Step, string? CurrentStep, string Next);
