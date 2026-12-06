using System.Text.Json;
using System.Text.Json.Serialization;
using OntologyPlayground.Api.Contracts;
using OntologyPlayground.Application.Guided;
using OntologyPlayground.Application.Sessions;
using OntologyPlayground.Domain;
using OntologyPlayground.Domain.Guided;
using OntologyPlayground.Domain.Ontology;

namespace OntologyPlayground.Api.IntegrationTests;

/// <summary>
/// The guided API contract lives in Api/Contracts. These tests pin the mapping from Application views and the JSON
/// property names the frontend (web/src/api/guided.ts) relies on.
/// </summary>
public sealed class GuidedContractsTests
{
    private static readonly JsonSerializerOptions ApiJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static readonly DecisionValue Answer = new(Relationship: new RelationshipValue(
        "reportsTo", RelationshipDirection.Forward, [PropertyCharacteristic.Functional], false, null));

    private static readonly StepItemView Item = new(
        "Employee.ReportsTo",
        GuidedItemKind.ForeignKey,
        ItemStatus.Decided,
        new TableFacts("Employee", 8, [new ColumnFacts("ReportsTo", "INTEGER", false, true)], ["ReportsTo → Employee"], ["Customer.SupportRepId"], TableRole.Concept),
        new RelationshipFacts(GuidedItemKind.ForeignKey, "Employee", "Employee", ["ReportsTo"], "Employee", "Employee", true, false, false),
        Answer,
        false,
        new ItemReveal(
            new Suggestion(
                "DefineRelationships:Employee.ReportsTo",
                GuidedStepKind.DefineRelationships,
                "Employee.ReportsTo",
                new DecisionValue(Relationship: new RelationshipValue("reportsTo", RelationshipDirection.Forward, [PropertyCharacteristic.Transitive], false, null)),
                new Provenance(ProvenanceKind.Suggested, null, [new Evidence("R1-R4", "Self reference.")], null)),
            new MatchResult(false, [new FieldMatch(DecisionField.Characteristics, false, ["Transitive"], ["Functional"])]),
            new WalkthroughNote(
                true,
                new DecisionValue(Relationship: new RelationshipValue("reportsTo", RelationshipDirection.Forward, [PropertyCharacteristic.Functional], true, null)),
                "Keep the direct manager.",
                new MatchResult(false, [new FieldMatch(DecisionField.Characteristics, false, [DecisionMatcher.InferChainToken], [])]),
                [new AssumptionNote(GuidedStepKind.NameConcepts, "MediaType", "File Format", "Media Type")]),
            [new ItemWarning("droppedAttributes", ["Quantity"])]));

    [Fact]
    public void Maps_every_field_of_an_item()
    {
        var dto = StepItemDto.From(Item);

        (dto.TargetId, dto.Kind, dto.Status, dto.FirstAnswerMatched).ShouldBe(("Employee.ReportsTo", GuidedItemKind.ForeignKey, ItemStatus.Decided, (bool?)false));
        dto.Table.ShouldNotBeNull().Columns.Single().ForeignKey.ShouldBeTrue();
        dto.Table.Incoming.ShouldBe(["Customer.SupportRepId"]);
        dto.Relationship.ShouldNotBeNull().SelfReference.ShouldBeTrue();
        dto.Answer!.Relationship!.Characteristics.ShouldBe([PropertyCharacteristic.Functional]);

        var reveal = dto.Reveal.ShouldNotBeNull();
        reveal.Suggestion.Rule.ShouldBe("R1-R4");
        reveal.Suggestion.Provenance.Kind.ShouldBe(ProvenanceKind.Suggested);
        reveal.Suggestion.Provenance.Evidence.Single().Description.ShouldBe("Self reference.");
        reveal.SuggestionMatch.Fields.Single().Unexpected.ShouldBe(["Functional"]);
        reveal.Walkthrough!.Expected!.Relationship!.InferChain.ShouldBeTrue();
        reveal.Walkthrough.Match!.Fields.Single().Missing.ShouldBe([DecisionMatcher.InferChainToken]);
        reveal.Walkthrough.Assumptions.Single().ShouldBe(new AssumptionNoteDto(GuidedStepKind.NameConcepts, "MediaType", "File Format", "Media Type"));
        reveal.Warnings.Single().Columns.ShouldBe(["Quantity"]);
    }

    [Fact]
    public void Maps_steps_counters_and_overviews()
    {
        var view = new StepView(GuidedStepKind.DefineRelationships, StepStatus.Current, "Intro.", new StepCounter(CounterBasis.Walkthrough, 3, 4, 1, 5, 10), [Item]);
        var overview = new SessionOverview("abc", "chinook", SessionStatus.Completed, true, GuidedStepKind.NameConcepts,
            [new StepSummary(GuidedStepKind.ClassifyTables, StepStatus.Completed)]);

        var stepDto = StepViewDto.From(view);
        var overviewDto = SessionOverviewDto.From(overview);

        stepDto.Counter.ShouldBe(new StepCounterDto(CounterBasis.Walkthrough, 3, 4, 1, 5, 10));
        stepDto.Items.Single().TargetId.ShouldBe("Employee.ReportsTo");
        (overviewDto.SessionId, overviewDto.CurrentStep, overviewDto.HasWalkthrough).ShouldBe(("abc", (GuidedStepKind?)GuidedStepKind.NameConcepts, true));
        overviewDto.Steps.Single().ShouldBe(new StepSummaryDto(GuidedStepKind.ClassifyTables, StepStatus.Completed));
    }

    [Fact]
    public void Serializes_the_property_names_the_frontend_expects()
    {
        var view = new StepView(GuidedStepKind.DefineRelationships, StepStatus.Current, null, new StepCounter(CounterBasis.Suggestion, 0, 0, 0, 1, 1), [Item]);
        var json = JsonSerializer.SerializeToElement(StepViewDto.From(view), ApiJson);
        var item = json.GetProperty("items")[0];
        var reveal = item.GetProperty("reveal");

        Names(json).ShouldBe(["counter", "intro", "items", "status", "step"]);
        Names(json.GetProperty("counter")).ShouldBe(["answered", "basis", "compared", "matched", "skipped", "total"]);
        Names(item).ShouldBe(["answer", "firstAnswerMatched", "impact", "kind", "mark", "metric", "relationship", "reveal", "status", "table", "targetId"]);
        Names(item.GetProperty("table")).ShouldBe(["columns", "incoming", "name", "outgoing", "role", "rowCount"]);
        Names(item.GetProperty("relationship")).ShouldBe(["columns", "fromLabel", "fromTable", "inferred", "kind", "selfReference", "targetIsEnumeration", "toLabel", "toTable"]);
        Names(item.GetProperty("answer").GetProperty("relationship")).ShouldBe(["characteristics", "defineValueClasses", "direction", "inferChain", "inverse", "name"]);
        Names(reveal).ShouldBe(["appliedSource", "llmMatch", "llmSuggestion", "suggestion", "suggestionMatch", "walkthrough", "warnings"]);
        Names(reveal.GetProperty("suggestion")).ShouldBe(["id", "proposedValue", "provenance", "rule", "step", "targetId"]);
        Names(reveal.GetProperty("walkthrough")).ShouldBe(["assumptions", "available", "expected", "explanation", "match"]);
        Names(reveal.GetProperty("suggestionMatch").GetProperty("fields")[0]).ShouldBe(["field", "matched", "missing", "unexpected"]);

        json.GetProperty("step").GetString().ShouldBe("defineRelationships");
        item.GetProperty("kind").GetString().ShouldBe("foreignKey");
        reveal.GetProperty("suggestionMatch").GetProperty("fields")[0].GetProperty("field").GetString().ShouldBe("characteristics");
        item.GetProperty("answer").GetProperty("relationship").GetProperty("characteristics")[0].GetString().ShouldBe("functional");
    }

    [Fact]
    public void Decision_requests_tolerate_missing_lists()
    {
        var name = new DecisionRequest("Track", null, new NameValueDto("Song", null, null), null).ToValue();
        var relationship = new DecisionRequest("Track.AlbumId", null, null, new RelationshipValueDto("appearsOn", RelationshipDirection.Forward, null, false, null)).ToValue();

        name.Name!.Synonyms.ShouldBeEmpty();
        relationship.Relationship!.Characteristics.ShouldBeEmpty();
        relationship.FitsStep(GuidedStepKind.DefineRelationships).ShouldBeTrue();
    }

    private static string[] Names(JsonElement element) =>
        [.. element.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)];
}
