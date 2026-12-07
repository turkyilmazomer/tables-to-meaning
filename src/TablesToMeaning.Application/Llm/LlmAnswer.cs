using System.Text.Json;
using System.Text.Json.Serialization;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Application.Llm;

/// <summary>The model's JSON answer for one table, as defined by <see cref="PromptBuilder.JsonSchema"/>.</summary>
internal sealed record LlmAnswer(
    LlmAnswer.RoleAnswer? Role,
    LlmAnswer.NameAnswer? Name,
    IReadOnlyList<LlmAnswer.ColumnAnswer>? Columns,
    IReadOnlyList<LlmAnswer.RelationshipAnswer>? Relationships,
    IReadOnlyList<LlmAnswer.CandidateAnswer>? CandidateReferences)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>Parses an answer; returns null and an error when the text is not valid for the schema.</summary>
    public static LlmAnswer? TryParse(string text, out string? error)
    {
        try
        {
            error = null;
            var answer = JsonSerializer.Deserialize<LlmAnswer>(text, Json);
            if (answer is null)
            {
                error = "The answer was empty.";
            }

            return answer;
        }
        catch (JsonException exception)
        {
            error = $"The answer is not valid JSON for the schema ({exception.Message}).";
            return null;
        }
    }

    public sealed record EvidenceAnswer(string Source, string Ref);

    public sealed record RoleAnswer(TableRole Value, double Confidence, string Rationale, IReadOnlyList<EvidenceAnswer>? Evidence);

    public sealed record NameAnswer(string Label, string Description, IReadOnlyList<string>? Synonyms, double Confidence, string Rationale, IReadOnlyList<EvidenceAnswer>? Evidence);

    public sealed record ColumnAnswer(string Column, string Label, double Confidence);

    public sealed record RelationshipAnswer(
        string Target,
        string Name,
        RelationshipDirection Direction,
        IReadOnlyList<PropertyCharacteristic>? Characteristics,
        bool InferChain,
        string? Inverse,
        double Confidence,
        string Rationale,
        IReadOnlyList<EvidenceAnswer>? Evidence);

    public sealed record CandidateAnswer(string Column, string TargetTable, string TargetColumn, string Name, double Confidence, string Rationale);
}
