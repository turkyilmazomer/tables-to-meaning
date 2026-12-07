namespace TablesToMeaning.Domain.Guided;

/// <summary>Fields compared when matching an answer.</summary>
public enum DecisionField
{
    /// <summary>Step 1 role.</summary>
    Role,

    /// <summary>Step 2 label (or synonym).</summary>
    Label,

    /// <summary>Step 3 relationship name.</summary>
    Name,

    /// <summary>Step 3 direction.</summary>
    Direction,

    /// <summary>Step 3 characteristics, including "also infer indirect chain".</summary>
    Characteristics,

    /// <summary>Step 4 grain table.</summary>
    Grain,

    /// <summary>Step 4 value on this database.</summary>
    Value,
}

/// <summary>Result of comparing one field.</summary>
/// <param name="Field">The field.</param>
/// <param name="Matched">Whether it matches.</param>
/// <param name="Missing">Expected tokens the answer lacks (characteristics only).</param>
/// <param name="Unexpected">Tokens in the answer that were not expected (characteristics only).</param>
public sealed record FieldMatch(DecisionField Field, bool Matched, IReadOnlyList<string> Missing, IReadOnlyList<string> Unexpected);

/// <summary>Result of comparing an answer with an expected answer.</summary>
/// <param name="IsMatch">All fields match.</param>
/// <param name="Fields">Per-field results.</param>
public sealed record MatchResult(bool IsMatch, IReadOnlyList<FieldMatch> Fields);

/// <summary>
/// Matching rules: step 1 compares roles; step 2 matches when the label equals the expected label or one of its synonyms
/// (ignoring case); step 3 judges name (ignoring case), direction and characteristics separately, and treats
/// "also infer indirect chain" as part of the characteristics; step 4 compares the grain table (ignoring case) and the
/// value on this database (relative tolerance <see cref="MetricTolerance"/>), so two expressions that compute the same
/// number at the same grain both match. An answer matches only when every field matches.
/// </summary>
public static class DecisionMatcher
{
    /// <summary>Characteristic token for "also infer indirect chain".</summary>
    public const string InferChainToken = "InferChain";

    /// <summary>Relative tolerance when comparing metric values.</summary>
    public const double MetricTolerance = 0.0001;

    private const double SmallestScale = 1e-9;

    /// <summary>Compares an answer with an expected answer for a step.</summary>
    /// <param name="step">The step.</param>
    /// <param name="actual">The user's answer.</param>
    /// <param name="expected">The expected answer (walkthrough or rule suggestion).</param>
    /// <returns>The per-field result.</returns>
    public static MatchResult Match(GuidedStepKind step, DecisionValue actual, DecisionValue expected)
    {
        List<FieldMatch> fields = step switch
        {
            GuidedStepKind.ClassifyTables => [Simple(DecisionField.Role, actual.Role is not null && actual.Role == expected.Role)],
            GuidedStepKind.NameConcepts => [Simple(DecisionField.Label, LabelMatches(actual.Name, expected.Name))],
            GuidedStepKind.DefineRelationships => RelationshipFields(actual.Relationship, expected.Relationship),
            GuidedStepKind.DefineMetrics => MetricFields(actual.Metric, expected.Metric),
            _ => [],
        };
        return new MatchResult(fields.Count > 0 && fields.All(field => field.Matched), fields);
    }

    /// <summary>Returns the characteristic tokens of an answer (characteristics plus the chain option).</summary>
    /// <param name="value">The relationship answer.</param>
    /// <returns>Sorted tokens.</returns>
    public static IReadOnlyList<string> CharacteristicTokens(RelationshipValue value) =>
        [.. value.Characteristics.Select(characteristic => characteristic.ToString())
            .Concat(value.InferChain ? [InferChainToken] : [])
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    private static bool LabelMatches(NameValue? actual, NameValue? expected)
    {
        if (actual is null || expected is null)
        {
            return false;
        }

        var label = actual.Label.Trim();
        return expected.Synonyms.Prepend(expected.Label).Any(candidate => string.Equals(candidate.Trim(), label, StringComparison.OrdinalIgnoreCase));
    }

    private static List<FieldMatch> RelationshipFields(RelationshipValue? actual, RelationshipValue? expected)
    {
        if (actual is null || expected is null)
        {
            return [Simple(DecisionField.Name, false), Simple(DecisionField.Direction, false), Simple(DecisionField.Characteristics, false)];
        }

        var actualTokens = CharacteristicTokens(actual);
        var expectedTokens = CharacteristicTokens(expected);
        var missing = expectedTokens.Except(actualTokens, StringComparer.Ordinal).ToList();
        var unexpected = actualTokens.Except(expectedTokens, StringComparer.Ordinal).ToList();
        return
        [
            Simple(DecisionField.Name, string.Equals(actual.Name.Trim(), expected.Name.Trim(), StringComparison.OrdinalIgnoreCase)),
            Simple(DecisionField.Direction, actual.Direction == expected.Direction),
            new FieldMatch(DecisionField.Characteristics, missing.Count == 0 && unexpected.Count == 0, missing, unexpected),
        ];
    }

    private static List<FieldMatch> MetricFields(MetricValue? actual, MetricValue? expected)
    {
        if (actual is null || expected is null)
        {
            return [Simple(DecisionField.Grain, false), Simple(DecisionField.Value, false)];
        }

        return
        [
            Simple(DecisionField.Grain, string.Equals(actual.Grain.Trim(), expected.Grain.Trim(), StringComparison.OrdinalIgnoreCase)),
            Simple(DecisionField.Value, SameValue(actual.Result, expected.Result)),
        ];
    }

    /// <summary>Whether two metric values agree within the relative tolerance (an unknown value never matches).</summary>
    /// <param name="actual">The answer's value.</param>
    /// <param name="expected">The expected value.</param>
    /// <returns><see langword="true"/> when both are known and agree.</returns>
    public static bool SameValue(double? actual, double? expected) =>
        actual is { } left && expected is { } right && Math.Abs(left - right) <= MetricTolerance * Math.Max(Math.Abs(right), SmallestScale);

    private static FieldMatch Simple(DecisionField field, bool matched) => new(field, matched, [], []);
}
