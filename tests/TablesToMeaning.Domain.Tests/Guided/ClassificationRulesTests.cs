using TablesToMeaning.Domain.Guided.Rules;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Tests.Fixtures;

namespace TablesToMeaning.Domain.Tests.Guided;

public sealed class ClassificationRulesTests
{
    [Theory]
    [InlineData("PlaylistTrack", TableRole.LinkTable, "C1")]
    [InlineData("OrderLine", TableRole.Concept, "C3")]
    [InlineData("Genre", TableRole.Enumeration, "C2")]
    [InlineData("Playlist", TableRole.Concept, "C3")]
    [InlineData("Artist", TableRole.Concept, "C3")]
    [InlineData("Employee", TableRole.Concept, "C3")]
    [InlineData("Track", TableRole.Concept, "C3")]
    public void Classifies_each_shape(string table, TableRole expected, string rule)
    {
        var outcome = ClassificationRules.Suggest(MusicSchema.Schema, MusicSchema.TableNamed(table));

        outcome.Value.Role.ShouldBe(expected);
        outcome.RuleId.ShouldBe(rule);
        outcome.Reason.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void An_enumeration_needs_rows()
    {
        var schema = MusicSchema.Schema with
        {
            Tables = [.. MusicSchema.Schema.Tables.Select(table => table.Name == "Genre" ? table with { RowCount = 0 } : table)],
        };

        ClassificationRules.Suggest(schema, schema.FindTable("Genre")!).Value.Role.ShouldBe(TableRole.Concept);
    }
}
