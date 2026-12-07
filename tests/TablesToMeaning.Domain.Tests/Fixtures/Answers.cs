using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Domain.Tests.Fixtures;

internal static class Answers
{
    public static DecisionValue Role(TableRole role) => new(Role: role);

    public static DecisionValue Name(string label, params string[] synonyms) => new(Name: new NameValue(label, null, synonyms));

    public static DecisionValue Relationship(
        string name,
        PropertyCharacteristic[]? characteristics = null,
        bool chain = false,
        string? inverse = null,
        RelationshipDirection direction = RelationshipDirection.Forward) =>
        new(Relationship: new RelationshipValue(name, direction, characteristics ?? [], chain, inverse));

    public static Decision Decided(GuidedStepKind step, string target, DecisionValue value) =>
        new(step, target, value, value, false, new Provenance(ProvenanceKind.UserEdited, null, [], null));

    public static GuidedSessionState With(params Decision[] decisions) =>
        decisions.Aggregate(GuidedSessionState.Start(), (state, decision) => state.WithDecision(decision));
}
