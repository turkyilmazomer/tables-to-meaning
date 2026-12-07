using TablesToMeaning.Application.Ingest;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Suggestions;

namespace TablesToMeaning.Application.Llm;

/// <summary>Adds the AI-proposed references that pass the value-coverage check to a session schema.</summary>
public static class LlmSchemaUpdater
{
    /// <summary>Evidence kind of AI-proposed references (used to replace them when suggestions are regenerated).</summary>
    public const string ProposalEvidence = "llm-proposed";

    /// <summary>Lists the proposed references of a suggestion set.</summary>
    /// <param name="set">The suggestions.</param>
    /// <returns>Candidates for the coverage check.</returns>
    public static IReadOnlyList<ReferenceCandidate> Candidates(LlmSuggestionSet set) =>
        [.. set.Tables.SelectMany(table => table.CandidateReferences.Select(candidate => new ReferenceCandidate(
            table.Table, candidate.Column, candidate.TargetTable, candidate.TargetColumn, candidate.Confidence, candidate.Rationale, table.ServedModel)))];

    /// <summary>Removes the references accepted from an earlier AI run, so a new run starts from the rule-based schema.</summary>
    /// <param name="schema">The session schema.</param>
    /// <returns>The schema without AI-proposed references.</returns>
    public static SessionSchema WithoutProposals(SessionSchema schema) => schema with
    {
        Schema = schema.Schema with
        {
            ForeignKeys = [.. schema.Schema.ForeignKeys.Where(foreignKey => foreignKey.Provenance.Evidence.All(evidence => evidence.Kind != ProposalEvidence))],
        },
    };

    /// <summary>Replaces earlier AI-proposed references with the ones from <paramref name="set"/> that pass the coverage check.</summary>
    /// <param name="schema">The session schema.</param>
    /// <param name="set">The suggestions.</param>
    /// <param name="database">The database to check against.</param>
    /// <param name="inferrer">The coverage checker.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated schema and how many references were accepted.</returns>
    public static async Task<(SessionSchema Schema, int Accepted)> ApplyAsync(
        SessionSchema schema,
        LlmSuggestionSet set,
        IngestedDatabase database,
        IForeignKeyInferrer inferrer,
        CancellationToken cancellationToken)
    {
        var withoutEarlier = WithoutProposals(schema).Schema;
        var accepted = await inferrer.ValidateCandidatesAsync(database, withoutEarlier, Candidates(set), cancellationToken);
        return (schema with { Schema = withoutEarlier.WithForeignKeys(accepted) }, accepted.Count);
    }
}
