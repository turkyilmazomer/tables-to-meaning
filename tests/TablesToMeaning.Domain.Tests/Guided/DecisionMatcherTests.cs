using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Tests.Fixtures;

namespace TablesToMeaning.Domain.Tests.Guided;

public sealed class DecisionMatcherTests
{
    [Fact]
    public void Classify_compares_roles()
    {
        DecisionMatcher.Match(GuidedStepKind.ClassifyTables, Answers.Role(TableRole.Concept), Answers.Role(TableRole.Concept)).IsMatch.ShouldBeTrue();
        DecisionMatcher.Match(GuidedStepKind.ClassifyTables, Answers.Role(TableRole.Concept), Answers.Role(TableRole.LinkTable)).IsMatch.ShouldBeFalse();
    }

    [Theory]
    [InlineData("File Format", true)]
    [InlineData("file format", true)]
    [InlineData("FORMAT", true)]
    [InlineData(" Media type ", true)]
    [InlineData("Media", false)]
    public void Name_matches_the_label_or_any_synonym_ignoring_case(string label, bool expected)
    {
        var walkthrough = Answers.Name("File Format", "Media type", "Format");

        DecisionMatcher.Match(GuidedStepKind.NameConcepts, Answers.Name(label), walkthrough).IsMatch.ShouldBe(expected);
    }

    [Fact]
    public void Relationship_judges_name_direction_and_characteristics_separately()
    {
        var expected = Answers.Relationship("appearsOn", [PropertyCharacteristic.Functional]);
        var actual = Answers.Relationship("AppearsOn", [PropertyCharacteristic.Functional], direction: RelationshipDirection.Reverse);

        var result = DecisionMatcher.Match(GuidedStepKind.DefineRelationships, actual, expected);

        result.IsMatch.ShouldBeFalse();
        result.Fields.Select(field => (field.Field, field.Matched)).ShouldBe(
            [(DecisionField.Name, true), (DecisionField.Direction, false), (DecisionField.Characteristics, true)]);
    }

    [Fact]
    public void Missing_indirect_chain_fails_the_characteristics_field_and_names_what_is_missing()
    {
        var expected = Answers.Relationship("reportsTo", [PropertyCharacteristic.Functional], chain: true);
        var actual = Answers.Relationship("reportsTo", [PropertyCharacteristic.Functional]);

        var result = DecisionMatcher.Match(GuidedStepKind.DefineRelationships, actual, expected);

        result.IsMatch.ShouldBeFalse();
        var characteristics = result.Fields.Single(field => field.Field == DecisionField.Characteristics);
        characteristics.Matched.ShouldBeFalse();
        characteristics.Missing.ShouldBe([DecisionMatcher.InferChainToken]);
        characteristics.Unexpected.ShouldBeEmpty();
        result.Fields.Where(field => field.Field != DecisionField.Characteristics).ShouldAllBe(field => field.Matched);
    }

    [Fact]
    public void Reports_unexpected_characteristics()
    {
        var expected = Answers.Relationship("reportsTo", [PropertyCharacteristic.Functional], chain: true);
        var actual = Answers.Relationship("reportsTo", [PropertyCharacteristic.Transitive]);

        var characteristics = DecisionMatcher.Match(GuidedStepKind.DefineRelationships, actual, expected).Fields[2];

        characteristics.Missing.ShouldBe(["Functional", DecisionMatcher.InferChainToken]);
        characteristics.Unexpected.ShouldBe(["Transitive"]);
    }
}
