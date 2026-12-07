using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Tests.Fixtures;

namespace TablesToMeaning.Domain.Tests.Guided;

public sealed class GuidedItemCatalogTests
{
    private static readonly GuidedSessionState Classified = Answers.With(
        Answers.Decided(GuidedStepKind.ClassifyTables, "PlaylistTrack", Answers.Role(TableRole.LinkTable)),
        Answers.Decided(GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Enumeration)));

    [Fact]
    public void Step_one_lists_every_table() =>
        GuidedItemCatalog.ItemsFor(GuidedStepKind.ClassifyTables, MusicSchema.Schema, GuidedSessionState.Start()).Count.ShouldBe(9);

    [Fact]
    public void Step_two_follows_the_users_roles_not_the_suggestions()
    {
        var items = GuidedItemCatalog.ItemsFor(GuidedStepKind.NameConcepts, MusicSchema.Schema, Classified).Select(item => item.TargetId).ToList();

        items.ShouldNotContain("PlaylistTrack");
        items.ShouldContain("Genre");
        items.Count.ShouldBe(8);
    }

    [Fact]
    public void Step_three_lists_foreign_keys_between_concepts_and_each_link_table()
    {
        var items = GuidedItemCatalog.ItemsFor(GuidedStepKind.DefineRelationships, MusicSchema.Schema, Classified);

        items.Select(item => item.TargetId).ShouldBe(
            ["Album.ArtistId", "Employee.ReportsTo", "OrderLine.OrderId", "OrderLine.TrackId", "PlaylistTrack", "Track.AlbumId", "Track.GenreId"]);
        items.Single(item => item.TargetId == "PlaylistTrack").Kind.ShouldBe(GuidedItemKind.LinkTable);
    }

    [Fact]
    public void Making_an_association_a_link_table_replaces_its_foreign_keys_with_one_item()
    {
        var state = Classified.WithDecision(Answers.Decided(GuidedStepKind.ClassifyTables, "OrderLine", Answers.Role(TableRole.LinkTable)));

        var items = GuidedItemCatalog.ItemsFor(GuidedStepKind.DefineRelationships, MusicSchema.Schema, state).Select(item => item.TargetId).ToList();

        items.ShouldContain("OrderLine");
        items.ShouldNotContain("OrderLine.OrderId");
        items.ShouldNotContain("OrderLine.TrackId");
    }
}
