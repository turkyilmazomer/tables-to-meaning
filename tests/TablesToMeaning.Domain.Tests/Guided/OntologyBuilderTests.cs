using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Tests.Fixtures;

namespace TablesToMeaning.Domain.Tests.Guided;

public sealed class OntologyBuilderTests
{
    private const string BaseIri = "https://example.org/music/";

    [Fact]
    public void Without_decisions_it_is_the_direct_mapping()
    {
        var built = OntologyBuilder.Build(MusicSchema.Schema, null, BaseIri);
        var mapped = DirectMapper.Map(MusicSchema.Schema, BaseIri);

        built.Classes.Count.ShouldBe(9);
        built.ObjectProperties.Select(property => property.Id).ShouldBe(mapped.ObjectProperties.Select(property => property.Id));
        built.ObjectProperties.ShouldAllBe(property => property.Source == ObjectPropertySource.ForeignKey);
    }

    [Fact]
    public void Link_tables_become_many_to_many_relationships_and_lose_their_class()
    {
        var state = Answers.With(Answers.Decided(GuidedStepKind.ClassifyTables, "PlaylistTrack", Answers.Role(TableRole.LinkTable)));

        var ontology = OntologyBuilder.Build(MusicSchema.Schema, state, BaseIri);

        ontology.Classes.ShouldNotContain(ontClass => ontClass.SourceTable == "PlaylistTrack");
        ontology.DataProperties.ShouldNotContain(property => property.SourceTable == "PlaylistTrack");
        var link = ontology.ObjectProperties.Single(property => property.Source == ObjectPropertySource.LinkTable);
        (link.DomainClassId, link.RangeClassId, link.SourceForeignKeyId).ShouldBe(("Playlist", "Track", "PlaylistTrack"));
    }

    [Fact]
    public void Enumerations_labels_descriptions_and_synonyms_come_from_decisions()
    {
        var state = Answers.With(
            Answers.Decided(GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Enumeration)),
            Answers.Decided(GuidedStepKind.NameConcepts, "Track", new DecisionValue(Name: new NameValue("Song", "A recording.", ["Track", "Recording"]))));

        var ontology = OntologyBuilder.Build(MusicSchema.Schema, state, BaseIri);

        ontology.Classes.Single(ontClass => ontClass.Id == "Genre").Role.ShouldBe(TableRole.Enumeration);
        var track = ontology.Classes.Single(ontClass => ontClass.Id == "Track");
        (track.Label, track.Description).ShouldBe(("Song", "A recording."));
        track.Synonyms.ShouldBe(["Track", "Recording"]);
        track.Provenance.Kind.ShouldBe(ProvenanceKind.UserEdited);
    }

    [Fact]
    public void Relationship_decisions_set_name_direction_characteristics_and_inverse()
    {
        var state = Answers.With(
            Answers.Decided(GuidedStepKind.DefineRelationships, "Track.AlbumId", Answers.Relationship("appearsOn", [PropertyCharacteristic.Functional], inverse: "hasTrack")),
            Answers.Decided(GuidedStepKind.DefineRelationships, "Album.ArtistId", Answers.Relationship("released", direction: RelationshipDirection.Reverse)));

        var ontology = OntologyBuilder.Build(MusicSchema.Schema, state, BaseIri);

        var appearsOn = ontology.ObjectProperties.Single(property => property.Id == "Track.appearsOn");
        appearsOn.Characteristics.ShouldBe([PropertyCharacteristic.Functional]);
        (appearsOn.InverseId, appearsOn.InverseName).ShouldBe(("Album.hasTrack", "hasTrack"));
        var released = ontology.ObjectProperties.Single(property => property.Id == "Artist.released");
        (released.DomainClassId, released.RangeClassId).ShouldBe(("Artist", "Album"));
    }

    [Fact]
    public void The_indirect_chain_option_adds_a_transitive_super_property()
    {
        var state = Answers.With(Answers.Decided(GuidedStepKind.DefineRelationships, "Employee.ReportsTo", Answers.Relationship("reportsTo", [PropertyCharacteristic.Functional], chain: true)));

        var ontology = OntologyBuilder.Build(MusicSchema.Schema, state, BaseIri);

        var direct = ontology.ObjectProperties.Single(property => property.Id == "Employee.reportsTo");
        var chain = ontology.ObjectProperties.Single(property => property.Id == "Employee.reportsToChain");
        direct.Characteristics.ShouldBe([PropertyCharacteristic.Functional]);
        direct.SuperPropertyIds.ShouldBe(["Employee.reportsToChain"]);
        chain.Characteristics.ShouldBe([PropertyCharacteristic.Transitive]);
        chain.Source.ShouldBe(ObjectPropertySource.Chain);
    }
}
