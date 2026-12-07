using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Guided.Rules;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Tests.Fixtures;

namespace TablesToMeaning.Domain.Tests.Guided;

public sealed class RelationshipRulesTests
{
    [Fact]
    public void Strips_id_suffixes_and_proposes_functional()
    {
        var outcome = RelationshipRules.SuggestForForeignKey(MusicSchema.ForeignKeyFrom("Track", "AlbumId"), GuidedSessionState.Start());

        var value = outcome.Value.Relationship.ShouldNotBeNull();
        value.Name.ShouldBe("hasAlbum");
        value.Direction.ShouldBe(RelationshipDirection.Forward);
        value.Characteristics.ShouldBe([PropertyCharacteristic.Functional]);
        value.InferChain.ShouldBeFalse();
        outcome.RuleId.ShouldBe("R1-R3");
    }

    [Fact]
    public void Proposes_a_self_reference_as_transitive_only()
    {
        var value = RelationshipRules.SuggestForForeignKey(MusicSchema.ForeignKeyFrom("Employee", "ReportsTo"), GuidedSessionState.Start()).Value.Relationship!;

        value.Name.ShouldBe("reportsTo");
        value.Characteristics.ShouldBe([PropertyCharacteristic.Transitive]);
    }

    [Fact]
    public void Mentions_enumeration_targets()
    {
        var state = Answers.With(Answers.Decided(GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Enumeration)));

        RelationshipRules.SuggestForForeignKey(MusicSchema.ForeignKeyFrom("Track", "GenreId"), state).Reason.ShouldContain("R6");
    }

    [Fact]
    public void Turns_a_link_table_into_a_many_to_many_relationship()
    {
        var table = MusicSchema.TableNamed("PlaylistTrack");
        var keys = GuidedItemCatalog.LinkKeys(MusicSchema.Schema, table);

        var outcome = RelationshipRules.SuggestForLinkTable(table, keys, GuidedSessionState.Start());

        keys.Select(key => key.ToTable).ShouldBe(["Playlist", "Track"]);
        outcome.Value.Relationship!.Name.ShouldBe("hasTrack");
        outcome.Value.Relationship.Characteristics.ShouldBeEmpty();
        outcome.RuleId.ShouldBe("R5");
    }
}
