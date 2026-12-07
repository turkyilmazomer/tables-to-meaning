using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Domain.Suggestions;

/// <summary>What the language model saw: everything, or the schema without values.</summary>
public enum LlmDataPolicy
{
    /// <summary>Schema, profiles, patterns, min/max and sample values.</summary>
    Full,

    /// <summary>Schema and counts only: no sample values, patterns or min/max.</summary>
    SchemaOnly,
}

/// <summary>AI suggestions for a database, produced table by table, with how they were produced.</summary>
/// <param name="Run">How and by which model they were produced.</param>
/// <param name="Tables">Suggestions per table.</param>
public sealed record LlmSuggestionSet(LlmRunInfo Run, IReadOnlyList<LlmTableSuggestion> Tables)
{
    /// <summary>Finds the suggestions for a table.</summary>
    /// <param name="table">The table name.</param>
    /// <returns>The suggestions, or <see langword="null"/>.</returns>
    public LlmTableSuggestion? Find(string table) =>
        Tables.FirstOrDefault(suggestion => string.Equals(suggestion.Table, table, StringComparison.OrdinalIgnoreCase));
}

/// <summary>How a suggestion set was produced.</summary>
/// <param name="Provider">Provider (for example <c>Anthropic</c>, <c>Ollama</c>).</param>
/// <param name="RequestedModel">The model that was asked.</param>
/// <param name="ServedModels">The models that actually answered (a server-side fallback can substitute one).</param>
/// <param name="PromptVersion">Version of the prompt and schema.</param>
/// <param name="DataPolicy">What was sent.</param>
/// <param name="GeneratedAt">When.</param>
/// <param name="DatabaseChecksum">SHA-256 of the database the suggestions were made for, when known.</param>
/// <param name="InputTokens">Total input tokens.</param>
/// <param name="OutputTokens">Total output tokens.</param>
public sealed record LlmRunInfo(
    string Provider,
    string RequestedModel,
    IReadOnlyList<string> ServedModels,
    string PromptVersion,
    LlmDataPolicy DataPolicy,
    DateTimeOffset GeneratedAt,
    string? DatabaseChecksum,
    long InputTokens,
    long OutputTokens);

/// <summary>A proposed value with the model's confidence, reason and cited evidence.</summary>
/// <typeparam name="T">Value type.</typeparam>
/// <param name="Value">The proposal.</param>
/// <param name="Confidence">Confidence between 0 and 1.</param>
/// <param name="Rationale">Why.</param>
/// <param name="Evidence">Cited facts (kind = source such as <c>value</c> or <c>column</c>, description = the reference).</param>
public sealed record LlmProposal<T>(T Value, double Confidence, string Rationale, IReadOnlyList<Evidence> Evidence);

/// <summary>A readable label for a column.</summary>
/// <param name="Column">Column name.</param>
/// <param name="Label">Proposed label.</param>
/// <param name="Confidence">Confidence between 0 and 1.</param>
public sealed record LlmColumnLabel(string Column, string Label, double Confidence);

/// <summary>A proposed relationship for a foreign key (<c>Table.Column</c>) or a link table (its name).</summary>
/// <param name="TargetId">Guided step 3 item identifier.</param>
/// <param name="Proposal">The proposal.</param>
public sealed record LlmRelationshipProposal(string TargetId, LlmProposal<RelationshipValue> Proposal);

/// <summary>A reference the schema does not declare, as proposed (accepted only after a coverage check).</summary>
/// <param name="Column">Referencing column of this table.</param>
/// <param name="TargetTable">Referenced table.</param>
/// <param name="TargetColumn">Referenced column.</param>
/// <param name="Name">Proposed relationship name.</param>
/// <param name="Confidence">Confidence between 0 and 1.</param>
/// <param name="Rationale">Why.</param>
public sealed record LlmCandidateReference(string Column, string TargetTable, string TargetColumn, string Name, double Confidence, string Rationale);

/// <summary>Everything proposed for one table.</summary>
/// <param name="Table">Table name.</param>
/// <param name="ServedModel">The model that answered for this table.</param>
/// <param name="Role">Proposed role (step 1).</param>
/// <param name="Name">Proposed name, description, synonyms and column labels (step 2).</param>
/// <param name="Relationships">Proposed relationships (step 3).</param>
/// <param name="CandidateReferences">Proposed undeclared references.</param>
/// <param name="Errors">Problems that remained after the repair rounds (the affected parts were dropped).</param>
public sealed record LlmTableSuggestion(
    string Table,
    string ServedModel,
    LlmProposal<TableRole>? Role,
    LlmProposal<NameValue>? Name,
    IReadOnlyList<LlmRelationshipProposal> Relationships,
    IReadOnlyList<LlmCandidateReference> CandidateReferences,
    IReadOnlyList<string> Errors);
