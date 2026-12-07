using TablesToMeaning.Application.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Domain.Suggestions;

namespace TablesToMeaning.Application.Llm;

/// <summary>Problems found in an answer, with the parts to drop if they cannot be repaired.</summary>
internal sealed class LlmAnswerCheck
{
    public List<string> Errors { get; } = [];

    public bool RoleInvalid { get; set; }

    public bool NameInvalid { get; set; }

    public HashSet<int> InvalidColumns { get; } = [];

    public HashSet<int> InvalidRelationships { get; } = [];

    public HashSet<int> InvalidCandidates { get; } = [];
}

/// <summary>
/// Checks what the JSON schema cannot: references must exist, names must be valid, a transitive relationship cannot be
/// functional, chains need a self-reference, and evidence may only cite facts that were sent (no values in schema-only mode).
/// </summary>
internal static class LlmAnswerValidator
{
    private const int MaxLabelLength = 80;

    private static readonly HashSet<string> EvidenceSources = new(StringComparer.Ordinal)
    {
        "column", "value", "profile", "foreignKey", "referencedBy", "neighbor", "name",
    };

    public static LlmAnswerCheck Validate(LlmAnswer answer, TableBrief brief, SchemaModel schema)
    {
        var check = new LlmAnswerCheck();
        var refs = new EvidenceRefs(brief);
        ValidateRole(answer, brief, refs, check);
        ValidateName(answer, refs, check);
        ValidateColumns(answer, brief, check);
        var validCandidates = ValidateCandidates(answer, brief, schema, check);
        ValidateRelationships(answer, brief, refs, validCandidates, check);
        return check;
    }

    private static void ValidateRole(LlmAnswer answer, TableBrief brief, EvidenceRefs refs, LlmAnswerCheck check)
    {
        if (answer.Role is not { } role)
        {
            Fail(check, "role: missing.", () => check.RoleInvalid = true);
            return;
        }

        if (role.Value == TableRole.LinkTable && !brief.CanBeLinkTable)
        {
            Fail(check, $"role: {brief.Table.Name} has fewer than two references, so it cannot be a link table.", () => check.RoleInvalid = true);
        }

        CheckConfidence(check, "role", role.Confidence, () => check.RoleInvalid = true);
        CheckEvidence(check, "role", role.Evidence, refs, () => check.RoleInvalid = true);
    }

    private static void ValidateName(LlmAnswer answer, EvidenceRefs refs, LlmAnswerCheck check)
    {
        if (answer.Name is not { } name)
        {
            Fail(check, "name: missing.", () => check.NameInvalid = true);
            return;
        }

        if (string.IsNullOrWhiteSpace(name.Label) || name.Label.Trim().Length > MaxLabelLength)
        {
            Fail(check, $"name.label: give a label of 1 to {MaxLabelLength} characters.", () => check.NameInvalid = true);
        }

        CheckConfidence(check, "name", name.Confidence, () => check.NameInvalid = true);
        CheckEvidence(check, "name", name.Evidence, refs, () => check.NameInvalid = true);
    }

    private static void ValidateColumns(LlmAnswer answer, TableBrief brief, LlmAnswerCheck check)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var columns = answer.Columns ?? [];
        for (var index = 0; index < columns.Count; index++)
        {
            var column = columns[index];
            var at = index;
            if (brief.Table.FindColumn(column.Column) is null || !seen.Add(column.Column))
            {
                Fail(check, $"columns[{index}]: '{column.Column}' is not a column of {brief.Table.Name} or appears twice.", () => check.InvalidColumns.Add(at));
            }
            else if (string.IsNullOrWhiteSpace(column.Label) || column.Label.Trim().Length > MaxLabelLength)
            {
                Fail(check, $"columns[{index}].label: give a label of 1 to {MaxLabelLength} characters.", () => check.InvalidColumns.Add(at));
            }

            CheckConfidence(check, $"columns[{index}]", column.Confidence, () => check.InvalidColumns.Add(at));
        }
    }

    private static HashSet<string> ValidateCandidates(LlmAnswer answer, TableBrief brief, SchemaModel schema, LlmAnswerCheck check)
    {
        var claimed = brief.Outgoing.SelectMany(foreignKey => foreignKey.FromColumns).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var valid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var candidates = answer.CandidateReferences ?? [];
        for (var index = 0; index < candidates.Count; index++)
        {
            var at = index;
            var problem = CandidateProblem(candidates[index], brief, schema, claimed);
            if (problem is null)
            {
                valid.Add($"{brief.Table.Name}.{candidates[index].Column}");
            }
            else
            {
                Fail(check, $"candidateReferences[{index}]: {problem}", () => check.InvalidCandidates.Add(at));
            }

            CheckConfidence(check, $"candidateReferences[{index}]", candidates[index].Confidence, () => check.InvalidCandidates.Add(at));
        }

        return valid;
    }

    private static string? CandidateProblem(LlmAnswer.CandidateAnswer candidate, TableBrief brief, SchemaModel schema, HashSet<string> claimed)
    {
        if (brief.Table.FindColumn(candidate.Column) is null || claimed.Contains(candidate.Column))
        {
            return $"'{candidate.Column}' is not an unreferenced column of {brief.Table.Name}.";
        }

        var target = schema.FindTable(candidate.TargetTable);
        var targetColumn = target?.FindColumn(candidate.TargetColumn);
        var targetIsKey = targetColumn is not null && (targetColumn.IsUnique || target!.GetPrimaryKey() is [var only] && only == targetColumn);
        if (!targetIsKey)
        {
            return $"'{candidate.TargetTable}.{candidate.TargetColumn}' is not a key or unique column.";
        }

        return AnswerValidator.IsValidRelationshipName(candidate.Name) ? null : "name: use lowerCamelCase letters, digits or underscores.";
    }

    private static void ValidateRelationships(LlmAnswer answer, TableBrief brief, EvidenceRefs refs, HashSet<string> candidateTargets, LlmAnswerCheck check)
    {
        var targets = brief.Outgoing.Select(TableBrief.Target).Concat(candidateTargets).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (answer.Role?.Value == TableRole.LinkTable)
        {
            targets.Add(brief.Table.Name);
        }

        var selfTargets = brief.Outgoing.Where(foreignKey => foreignKey.IsSelfReference).Select(TableBrief.Target)
            .Concat((answer.CandidateReferences ?? []).Where(candidate => string.Equals(candidate.TargetTable, brief.Table.Name, StringComparison.OrdinalIgnoreCase)).Select(candidate => $"{brief.Table.Name}.{candidate.Column}"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var relationships = answer.Relationships ?? [];
        for (var index = 0; index < relationships.Count; index++)
        {
            var at = index;
            void Invalid() => check.InvalidRelationships.Add(at);
            var problem = RelationshipProblem(relationships[index], targets, selfTargets);
            if (problem is not null)
            {
                Fail(check, $"relationships[{index}]: {problem}", Invalid);
            }

            CheckConfidence(check, $"relationships[{index}]", relationships[index].Confidence, Invalid);
            CheckEvidence(check, $"relationships[{index}]", relationships[index].Evidence, refs, Invalid);
        }
    }

    private static string? RelationshipProblem(LlmAnswer.RelationshipAnswer relationship, HashSet<string> targets, HashSet<string> selfTargets)
    {
        var characteristics = relationship.Characteristics ?? [];
        if (!targets.Contains(relationship.Target))
        {
            return $"target '{relationship.Target}' is not one of: {string.Join(", ", targets.Order(StringComparer.Ordinal))}.";
        }

        var inverseInvalid = relationship.Inverse is { Length: > 0 } inverse && !AnswerValidator.IsValidRelationshipName(inverse);
        if (!AnswerValidator.IsValidRelationshipName(relationship.Name) || inverseInvalid)
        {
            return "names must start with a letter and use only letters, digits or underscores.";
        }

        if (characteristics.Contains(PropertyCharacteristic.Transitive) && characteristics.Contains(PropertyCharacteristic.Functional))
        {
            return "a transitive relationship cannot be functional; keep it functional and set inferChain instead.";
        }

        return relationship.InferChain && !selfTargets.Contains(relationship.Target)
            ? "inferChain: only a self-reference can have an indirect chain."
            : null;
    }

    private static void CheckConfidence(LlmAnswerCheck check, string path, double confidence, Action invalid)
    {
        if (confidence is < 0 or > 1 || double.IsNaN(confidence))
        {
            Fail(check, $"{path}.confidence: use a number between 0 and 1.", invalid);
        }
    }

    private static void CheckEvidence(LlmAnswerCheck check, string path, IReadOnlyList<LlmAnswer.EvidenceAnswer>? evidence, EvidenceRefs refs, Action invalid)
    {
        foreach (var item in (evidence ?? []).Where(item => !EvidenceSources.Contains(item.Source) || !refs.Allows(item.Source, item.Ref)))
        {
            Fail(check, $"{path}.evidence: '{item.Source}: {item.Ref}' is not a fact from the message.", invalid);
        }
    }

    private static void Fail(LlmAnswerCheck check, string message, Action mark)
    {
        check.Errors.Add(message);
        mark();
    }

    /// <summary>The references the model may cite, derived from what was sent.</summary>
    private sealed class EvidenceRefs(TableBrief brief)
    {
        private readonly HashSet<string> _columns = brief.Table.Columns
            .SelectMany(column => new[] { column.Name, $"{brief.Table.Name}.{column.Name}" })
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _references = brief.Outgoing
            .SelectMany(foreignKey => new[] { TableBrief.Target(foreignKey), foreignKey.FromColumns[0], $"{foreignKey.ToTable}.{foreignKey.ToColumns[0]}" })
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _incoming = brief.Incoming.Select(TableBrief.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _neighbors = brief.Neighbors
            .SelectMany(neighbor => neighbor.Columns.Select(column => $"{neighbor.Name}.{column.Name}").Append(neighbor.Name))
            .Concat(brief.OtherTables.SelectMany(other => other.GetPrimaryKey().Select(column => $"{other.Name}.{column.Name}").Append(other.Name)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        public bool Allows(string source, string reference)
        {
            var checks = new Dictionary<string, Func<string, bool>>(StringComparer.Ordinal)
            {
                ["value"] = value => brief.Policy == LlmDataPolicy.Full && _columns.Contains(value),
                ["column"] = _columns.Contains,
                ["profile"] = _columns.Contains,
                ["foreignKey"] = _references.Contains,
                ["referencedBy"] = _incoming.Contains,
                ["neighbor"] = _neighbors.Contains,
                ["name"] = value => _columns.Contains(value) || string.Equals(value, brief.Table.Name, StringComparison.OrdinalIgnoreCase),
            };
            return checks.TryGetValue(source, out var allows) && allows(reference);
        }
    }
}
