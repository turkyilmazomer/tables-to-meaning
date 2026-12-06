using OntologyPlayground.Domain.Guided;
using OntologyPlayground.Domain.Ontology;
using OntologyPlayground.Domain.Querying;
using OntologyPlayground.Domain.Tests.Fixtures;

namespace OntologyPlayground.Domain.Tests.Querying;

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
}
