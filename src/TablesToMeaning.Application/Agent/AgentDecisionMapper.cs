using TablesToMeaning.Application.Errors;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Application.Agent;

/// <summary>
/// Converts between the guided flow's answers and the build tools' flat <see cref="AgentDecision"/>, and names steps,
/// roles and characteristics the way the tools write them (camelCase words, not enum numbers).
/// </summary>
public static class AgentDecisionMapper
{
    private const string ValueList = "valueList";
    private const int EchoLength = 40;

    /// <summary>The steps in which decisions are made.</summary>
    public static readonly IReadOnlyList<GuidedStepKind> BuildSteps =
        [GuidedStepKind.ClassifyTables, GuidedStepKind.NameConcepts, GuidedStepKind.DefineRelationships, GuidedStepKind.DefineMetrics];

    /// <summary>A step's name as the API writes it.</summary>
    /// <param name="step">The step.</param>
    /// <returns>For example <c>classifyTables</c>.</returns>
    public static string StepName(GuidedStepKind step) => Camel(step.ToString());

    /// <summary>A word as the API writes it.</summary>
    /// <param name="value">An enum value.</param>
    /// <returns>Its name in camelCase.</returns>
    public static string Camel<T>(T value)
        where T : struct, Enum => Camel(value.ToString());

    /// <summary>A role as the tools write it: concept, linkTable or valueList.</summary>
    /// <param name="role">The role.</param>
    /// <returns>The word.</returns>
    public static string RoleName(TableRole role) => role == TableRole.Enumeration ? ValueList : Camel(role.ToString());

    /// <summary>Converts a recorded answer for the tools.</summary>
    /// <param name="value">The answer.</param>
    /// <returns>The flat decision.</returns>
    public static AgentDecision ToAgent(DecisionValue value) => value switch
    {
        { Role: { } role } => new AgentDecision(Role: RoleName(role)),
        { Name: { } name } => new AgentDecision(Label: name.Label, Description: name.Description, Synonyms: name.Synonyms),
        { Relationship: { } relationship } => new AgentDecision(
            Name: relationship.Name,
            Direction: Camel(relationship.Direction.ToString()),
            Characteristics: [.. relationship.Characteristics.Select(characteristic => Camel(characteristic.ToString()))],
            InferChain: relationship.InferChain,
            Inverse: relationship.Inverse,
            DefineValueClasses: relationship.DefineValueClasses),
        { Metric: { } metric } => Metric(metric),
        _ => new AgentDecision(),
    };

    /// <summary>A metric definition for the tools.</summary>
    /// <param name="metric">The definition.</param>
    /// <returns>The flat decision.</returns>
    public static AgentDecision Metric(MetricValue metric) =>
        new(Label: metric.Label, Description: metric.Description, Grain: metric.Grain, Expression: metric.Expression, Format: Camel(metric.Format.ToString()), Value: metric.Result);

    /// <summary>Reads the tools' decision for a step; a missing or unknown field is refused with the reason.</summary>
    /// <param name="step">The step.</param>
    /// <param name="decision">The decision.</param>
    /// <returns>The answer for the guided flow.</returns>
    public static DecisionValue FromAgent(GuidedStepKind step, AgentDecision? decision)
    {
        var given = decision ?? throw Invalid("send the decision's fields for this step");
        return step switch
        {
            GuidedStepKind.ClassifyTables => new DecisionValue(Role: Role(given.Role)),
            GuidedStepKind.NameConcepts => new DecisionValue(Name: new NameValue(Required(given.Label, "label"), Blank(given.Description), given.Synonyms ?? [])),
            GuidedStepKind.DefineRelationships => new DecisionValue(Relationship: Relationship(given)),
            GuidedStepKind.DefineMetrics => new DecisionValue(Metric: new MetricValue(
                Required(given.Label, "label"),
                Blank(given.Description),
                Required(given.Grain, "grain"),
                Required(given.Expression, "expression"),
                Parse<MetricFormat>(given.Format ?? nameof(MetricFormat.Number), "format", "number, currency, percent or minutes"))),
            _ => throw new AgentToolException(UserError.Of("agent.notBuildStep")),
        };
    }

    private static RelationshipValue Relationship(AgentDecision given) => new(
        Required(given.Name, "name"),
        Parse<RelationshipDirection>(given.Direction ?? nameof(RelationshipDirection.Forward), "direction", "forward or reverse"),
        [.. (given.Characteristics ?? []).Select(word => Parse<PropertyCharacteristic>(word, "characteristics", "functional, inverseFunctional, transitive or symmetric")).Distinct()],
        given.InferChain ?? false,
        Blank(given.Inverse),
        given.DefineValueClasses ?? false);

    private static TableRole Role(string? role)
    {
        var word = Required(role, "role");
        return string.Equals(word, ValueList, StringComparison.OrdinalIgnoreCase) ? TableRole.Enumeration : Parse<TableRole>(word, "role", "concept, linkTable or valueList");
    }

    private static T Parse<T>(string word, string field, string allowed)
        where T : struct, Enum =>
        Enum.TryParse<T>(word.Trim(), ignoreCase: true, out var value) && Enum.IsDefined(value) && !int.TryParse(word, out _)
            ? value
            : throw Invalid($"{field} must be {allowed}, not \"{Shorten(word)}\"");

    private static string Required(string? value, string field) =>
        string.IsNullOrWhiteSpace(value) ? throw Invalid($"{field} is required in this step") : value.Trim();

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static AgentToolException Invalid(string reason) => new(UserError.Of("agent.invalidDecision", ("reason", reason)));

    private static string Shorten(string text) => text.Length <= EchoLength ? text : string.Concat(text.AsSpan(0, EchoLength), "…");

    private static string Camel(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
