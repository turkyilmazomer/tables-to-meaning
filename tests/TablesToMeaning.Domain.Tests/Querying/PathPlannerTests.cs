using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Querying;
using TablesToMeaning.Domain.Tests.Fixtures;

namespace TablesToMeaning.Domain.Tests.Querying;

public sealed class PathPlannerTests
{
    private static readonly OntologyModel Ontology = OntologyBuilder.Build(
        MusicSchema.Schema,
        Answers.With(
            Answers.Decided(GuidedStepKind.ClassifyTables, "PlaylistTrack", Answers.Role(TableRole.LinkTable)),
            Answers.Decided(GuidedStepKind.DefineRelationships, "Employee.ReportsTo", Answers.Relationship("reportsTo", [PropertyCharacteristic.Functional], chain: true)),
            Answers.Decided(GuidedStepKind.DefineRelationships, "PlaylistTrack", Answers.Relationship("contains"))),
        "https://example.org/kg/");

    [Fact]
    public void Plans_shortest_paths_from_the_first_class_in_both_directions()
    {
        var paths = PathPlanner.Plan(Ontology, ["OrderLine", "Genre", "Artist", "Playlist"]);

        paths.Select(path => path.ToClassId).ShouldBe(["Genre", "Artist", "Playlist"]);
        paths.ShouldAllBe(path => path.Count == 1);
        paths[0].Steps.Select(step => (step.FromClassId, step.ToClassId, step.Forward)).ShouldBe([("OrderLine", "Track", true), ("Track", "Genre", true)]);
        paths[1].Steps.Select(step => step.ToClassId).ShouldBe(["Track", "Album", "Artist"]);
        var linkStep = paths[2].Steps[^1];
        paths[2].Steps.Count.ShouldBe(2);
        (linkStep.FromClassId, linkStep.ToClassId, linkStep.Forward).ShouldBe(("Track", "Playlist", false), "OrderLine → Track, then the link table's relationship backwards");
        Ontology.ObjectProperties.Single(property => property.Id == linkStep.PropertyId).Source.ShouldBe(ObjectPropertySource.LinkTable);
    }

    [Fact]
    public void Reports_unreachable_classes_and_needs_two_classes()
    {
        var paths = PathPlanner.Plan(Ontology, ["Track", "Employee"]);

        paths.Single().Count.ShouldBe(0);
        paths.Single().Steps.ShouldBeEmpty();
        PathPlanner.Plan(Ontology, ["Track", "Track"]).ShouldBeEmpty();
    }

    [Fact]
    public void Counts_equally_short_paths()
    {
        var twoWays = Ontology with
        {
            ObjectProperties = [.. Ontology.ObjectProperties, Ontology.ObjectProperties.Single(property => property.DomainClassId == "Track" && property.RangeClassId == "Genre") with { Id = "Track.alsoGenre" }],
        };

        PathPlanner.Plan(twoWays, ["Track", "Genre"]).Single().Count.ShouldBe(2);
    }

    [Fact]
    public void Lists_every_equally_short_path_with_the_first_as_before_and_none_for_a_single_path()
    {
        var path = PathPlanner.Plan(TwoWaysToPlaylist, ["OrderLine", "Playlist"]).Single();

        path.Count.ShouldBe(2);
        var alternatives = path.Alternatives.ShouldNotBeNull();
        alternatives.Select(steps => steps[^1].PropertyId).ShouldBe([LinkProperty, "Track.featuredIn"], "property id order, as the search meets them");
        path.Steps.ShouldBe(alternatives[0]);
        path.Resolved.ShouldBeFalse();
        path.CandidatePaths().Count().ShouldBe(2);
        PathPlanner.Plan(Ontology, ["OrderLine", "Playlist"]).Single().Alternatives.ShouldBeNull();
    }

    [Fact]
    public void Lists_at_most_four_paths_but_counts_all()
    {
        var genre = Ontology.ObjectProperties.Single(property => property.DomainClassId == "Track" && property.RangeClassId == "Genre");
        var fiveWays = Ontology with
        {
            ObjectProperties = [.. Ontology.ObjectProperties, .. Enumerable.Range(1, 4).Select(index => genre with { Id = $"Track.genre{index}" })],
        };

        var path = PathPlanner.Plan(fiveWays, ["Track", "Genre"]).Single();

        path.Count.ShouldBe(5);
        path.Alternatives.ShouldNotBeNull().Count.ShouldBe(PathPlanner.MaxListedPaths);
    }

    [Fact]
    public void Resolves_the_path_whose_tables_the_query_reads()
    {
        var planned = PathPlanner.Plan(TwoWaysToPlaylist, ["OrderLine", "Playlist"]);

        var direct = PathPlanner.Resolve(planned, TwoWaysToPlaylist, ["orderline", "Track", "Playlist"]).Single();
        var throughLinkTable = PathPlanner.Resolve(planned, TwoWaysToPlaylist, ["OrderLine", "Track", "Playlist", "PlaylistTrack"]).Single();
        var neither = PathPlanner.Resolve(planned, TwoWaysToPlaylist, ["OrderLine", "Playlist"]).Single();

        (direct.Resolved, direct.Steps[^1].PropertyId).ShouldBe((true, "Track.featuredIn"));
        direct.CandidatePaths().ShouldHaveSingleItem();
        (throughLinkTable.Resolved, throughLinkTable.Steps[^1].PropertyId).ShouldBe((true, LinkProperty), "reading the link table means its path, though the direct one's tables are read too");
        (neither.Resolved, neither.Steps).ShouldBe((false, planned[0].Steps));
        PathPlanner.Resolve(PathPlanner.Plan(Ontology, ["OrderLine", "Genre"]), Ontology, []).Single().Resolved.ShouldBeFalse("a single path is left as it is");
    }

    private static string LinkProperty => Ontology.ObjectProperties.Single(property => property.Source == ObjectPropertySource.LinkTable).Id;

    /// <summary>OrderLine → Track → Playlist through the link table, or through a direct (made-up) foreign key.</summary>
    private static OntologyModel TwoWaysToPlaylist => Ontology with
    {
        ObjectProperties =
        [
            .. Ontology.ObjectProperties,
            Ontology.ObjectProperties.Single(property => property.DomainClassId == "Track" && property.RangeClassId == "Genre") with { Id = "Track.featuredIn", RangeClassId = "Playlist", InverseId = null },
        ],
    };
}
