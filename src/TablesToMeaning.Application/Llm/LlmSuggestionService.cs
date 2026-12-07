using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Domain.Suggestions;

namespace TablesToMeaning.Application.Llm;

/// <summary>Progress of a suggestion run.</summary>
/// <param name="Table">Table just finished.</param>
/// <param name="Done">Tables finished so far.</param>
/// <param name="Total">All tables.</param>
/// <param name="ServedModel">Model that answered.</param>
/// <param name="Errors">Problems left after repair rounds.</param>
public sealed record LlmProgress(string Table, int Done, int Total, string ServedModel, int Errors);

/// <summary>
/// Produces AI suggestions table by table in foreign key order (referenced tables first), passing labels suggested
/// for neighbors as context. Each answer is validated; up to <see cref="MaxRepairRounds"/> follow-ups ask the model to
/// fix the problems, and parts that are still invalid are dropped (the rules cover those items).
/// </summary>
public sealed class LlmSuggestionService(TimeProvider timeProvider)
{
    /// <summary>Repair rounds after the first answer.</summary>
    public const int MaxRepairRounds = 2;

    /// <summary>Output token limit per answer.</summary>
    public const int MaxOutputTokens = 8000;

    /// <summary>Orders tables so that referenced tables come before the tables that reference them.</summary>
    /// <param name="schema">The schema.</param>
    /// <returns>Tables in suggestion order (cycles are broken alphabetically).</returns>
    public static IReadOnlyList<TableInfo> Order(SchemaModel schema)
    {
        var remaining = schema.Tables.OrderBy(table => table.Name, StringComparer.Ordinal).ToList();
        var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ordered = new List<TableInfo>();
        while (remaining.Count > 0)
        {
            var ready = remaining.FirstOrDefault(table => schema.ForeignKeys
                .Where(foreignKey => Same(foreignKey.FromTable, table.Name) && !Same(foreignKey.ToTable, table.Name))
                .All(foreignKey => done.Contains(foreignKey.ToTable) || schema.FindTable(foreignKey.ToTable) is null)) ?? remaining[0];
            ordered.Add(ready);
            done.Add(ready.Name);
            remaining.Remove(ready);
        }

        return ordered;
    }

    /// <summary>Builds the prompts that would be sent, in order (neighbor labels are only known during a real run).</summary>
    /// <param name="schema">Schema and profiles.</param>
    /// <param name="policy">What may be sent.</param>
    /// <returns>Table and user message pairs.</returns>
    public static IReadOnlyList<(string Table, string User)> Preview(SessionSchema schema, LlmDataPolicy policy) =>
        [.. Order(schema.Schema).Select(table =>
            (table.Name, PromptBuilder.UserMessage(TableBrief.Create(schema.Schema, schema.Profiles, table, policy, new Dictionary<string, string>()))))];

    /// <summary>Runs the model over every table.</summary>
    /// <param name="schema">Schema (with declared and inferred foreign keys) and profiles.</param>
    /// <param name="policy">What may be sent.</param>
    /// <param name="client">The model client.</param>
    /// <param name="databaseChecksum">Checksum of the database, recorded in the result.</param>
    /// <param name="progress">Called after each table.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The suggestions and how they were produced.</returns>
    public async Task<LlmSuggestionSet> GenerateAsync(
        SessionSchema schema,
        LlmDataPolicy policy,
        ILlmClient client,
        string? databaseChecksum,
        Func<LlmProgress, Task>? progress,
        CancellationToken cancellationToken)
    {
        var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var tables = new List<LlmTableSuggestion>();
        var served = new SortedSet<string>(StringComparer.Ordinal);
        long input = 0;
        long output = 0;
        var order = Order(schema.Schema);
        foreach (var table in order)
        {
            var brief = TableBrief.Create(schema.Schema, schema.Profiles, table, policy, labels);
            var (suggestion, usedInput, usedOutput) = await SuggestTableAsync(brief, schema.Schema, client, cancellationToken);
            tables.Add(suggestion);
            served.Add(suggestion.ServedModel);
            input += usedInput;
            output += usedOutput;
            if (suggestion.Name is { } name)
            {
                labels[table.Name] = name.Value.Label;
            }

            if (progress is not null)
            {
                await progress(new LlmProgress(table.Name, tables.Count, order.Count, suggestion.ServedModel, suggestion.Errors.Count));
            }
        }

        var run = new LlmRunInfo(client.Info.Provider, client.Info.Model, [.. served], PromptBuilder.Version, policy, timeProvider.GetUtcNow(), databaseChecksum, input, output);
        return new LlmSuggestionSet(run, tables);
    }

    private static async Task<(LlmTableSuggestion Suggestion, long Input, long Output)> SuggestTableAsync(
        TableBrief brief,
        SchemaModel schema,
        ILlmClient client,
        CancellationToken cancellationToken)
    {
        var messages = new List<LlmMessage> { new(LlmRole.User, PromptBuilder.UserMessage(brief)) };
        long input = 0;
        long output = 0;
        LlmAnswer? answer = null;
        LlmAnswerCheck? check = null;
        var servedModel = client.Info.Model;
        for (var round = 0; round <= MaxRepairRounds; round++)
        {
            var completion = await client.CompleteJsonAsync(new LlmRequest(PromptBuilder.System, messages, PromptBuilder.JsonSchema, MaxOutputTokens), cancellationToken);
            input += completion.InputTokens;
            output += completion.OutputTokens;
            servedModel = completion.ServedModel;
            if (completion.Refusal is not null)
            {
                return (Empty(brief.Table.Name, servedModel, $"The model declined ({completion.Refusal})."), input, output);
            }

            answer = LlmAnswer.TryParse(completion.Json, out var parseError);
            check = answer is null ? null : LlmAnswerValidator.Validate(answer, brief, schema);
            var problems = parseError is not null ? [parseError] : check!.Errors;
            if (problems.Count == 0 || round == MaxRepairRounds)
            {
                break;
            }

            messages.Add(new LlmMessage(LlmRole.Assistant, completion.Json));
            messages.Add(new LlmMessage(LlmRole.User, PromptBuilder.RepairMessage(problems)));
        }

        return answer is null || check is null
            ? (Empty(brief.Table.Name, servedModel, "No valid answer after the repair rounds."), input, output)
            : (Convert(brief, answer, check, servedModel), input, output);
    }

    private static LlmTableSuggestion Convert(TableBrief brief, LlmAnswer answer, LlmAnswerCheck check, string servedModel)
    {
        var columnLabels = (answer.Columns ?? [])
            .Where((_, index) => !check.InvalidColumns.Contains(index))
            .ToDictionary(column => column.Column, column => column.Label.Trim(), StringComparer.OrdinalIgnoreCase);
        var role = check.RoleInvalid ? null : ToRole(answer.Role);
        var name = check.NameInvalid ? null : ToName(answer.Name, columnLabels);
        var relationships = (answer.Relationships ?? [])
            .Where((_, index) => !check.InvalidRelationships.Contains(index))
            .Select(ToRelationship)
            .ToList();
        var candidates = (answer.CandidateReferences ?? [])
            .Where((_, index) => !check.InvalidCandidates.Contains(index))
            .Select(candidate => new LlmCandidateReference(candidate.Column, candidate.TargetTable, candidate.TargetColumn, candidate.Name.Trim(), candidate.Confidence, candidate.Rationale))
            .ToList();
        return new LlmTableSuggestion(brief.Table.Name, servedModel, role, name, relationships, candidates, check.Errors);
    }

    private static LlmProposal<TableRole>? ToRole(LlmAnswer.RoleAnswer? role) =>
        role is null ? null : new LlmProposal<TableRole>(role.Value, role.Confidence, role.Rationale, Evidence(role.Evidence));

    private static LlmProposal<NameValue>? ToName(LlmAnswer.NameAnswer? name, Dictionary<string, string> columnLabels)
    {
        if (name is null)
        {
            return null;
        }

        var description = string.IsNullOrWhiteSpace(name.Description) ? null : name.Description.Trim();
        var synonyms = (name.Synonyms ?? []).Select(synonym => synonym.Trim()).Where(synonym => synonym.Length > 0).ToList();
        var value = new NameValue(name.Label.Trim(), description, synonyms, columnLabels.Count == 0 ? null : columnLabels);
        return new LlmProposal<NameValue>(value, name.Confidence, name.Rationale, Evidence(name.Evidence));
    }

    private static LlmRelationshipProposal ToRelationship(LlmAnswer.RelationshipAnswer relationship)
    {
        var inverse = string.IsNullOrWhiteSpace(relationship.Inverse) ? null : relationship.Inverse.Trim();
        var characteristics = (relationship.Characteristics ?? []).Distinct().Order().ToList();
        var value = new RelationshipValue(relationship.Name.Trim(), relationship.Direction, characteristics, relationship.InferChain, inverse);
        return new LlmRelationshipProposal(relationship.Target, new LlmProposal<RelationshipValue>(value, relationship.Confidence, relationship.Rationale, Evidence(relationship.Evidence)));
    }

    private static List<Evidence> Evidence(IReadOnlyList<LlmAnswer.EvidenceAnswer>? evidence) =>
        [.. (evidence ?? []).Select(item => new Evidence(item.Source, item.Ref))];

    private static LlmTableSuggestion Empty(string table, string servedModel, string error) => new(table, servedModel, null, null, [], [], [error]);

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
