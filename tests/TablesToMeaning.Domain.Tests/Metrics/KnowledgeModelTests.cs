using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Mapping;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Domain.Shapes;
using TablesToMeaning.Domain.Tests.Fixtures;

namespace TablesToMeaning.Domain.Tests.Metrics;

public sealed class KnowledgeModelTests
{
    private const string BaseIri = "https://example.org/kg/";

    [Fact]
    public void Individual_iris_encode_keys_like_r2rml_templates()
    {
        var data = DataIris.DataNamespace("https://example.org/kg#");

        data.ShouldBe("https://example.org/kg/data/");
        DataIris.Individual(data, "OrderDetails", ["10248", "a b/ç"]).ShouldBe("https://example.org/kg/data/OrderDetails/10248;a%20b%2Fç");
    }

    [Fact]
    public void Triples_have_stable_ids_and_escaped_ntriples()
    {
        var triple = new GraphTriple("https://e/s", "https://e/p", GraphTerm.Literal("say \"hi\"\n\\", RdfVocabulary.XsdString));

        triple.ToNTriples().ShouldBe("<https://e/s> <https://e/p> \"say \\\"hi\\\"\\n\\\\\"^^<http://www.w3.org/2001/XMLSchema#string> .");
        triple.Id.Length.ShouldBe(16);
        triple.Id.ShouldBe(new GraphTriple("https://e/s", "https://e/p", GraphTerm.Literal("say \"hi\"\n\\", RdfVocabulary.XsdString)).Id);
        GraphTerm.Iri("https://e/o").ToNTriples().ShouldBe("<https://e/o>");
    }

    [Fact]
    public void The_mapping_has_class_link_and_reverse_maps()
    {
        var state = Answers.With(
            Answers.Decided(GuidedStepKind.ClassifyTables, "PlaylistTrack", Answers.Role(TableRole.LinkTable)),
            Answers.Decided(GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Enumeration)),
            Answers.Decided(GuidedStepKind.DefineRelationships, "Album.ArtistId", Answers.Relationship("hasAlbum", direction: RelationshipDirection.Reverse)),
            Answers.Decided(GuidedStepKind.DefineRelationships, "PlaylistTrack", Answers.Relationship("contains")));
        var ontology = OntologyBuilder.Build(MusicSchema.Schema, state, BaseIri);

        var mapping = MappingBuilder.Build(MusicSchema.Schema, state, ontology);

        mapping.MappingNamespace.ShouldBe("https://example.org/kg/mapping#");
        var orders = mapping.TriplesMaps.Single(map => map.Id == "Orders");
        orders.IsView.ShouldBeTrue();
        orders.Sql.ShouldContain("strftime('%Y-%m-%dT%H:%M:%S', \"PlacedAt\")");
        var genre = mapping.TriplesMaps.Single(map => map.Id == "Genre");
        genre.ClassIri.ShouldBe(RdfVocabulary.SkosConcept);
        genre.PredicateObjects.Select(objectMap => objectMap.PredicateIri).ShouldContain(RdfVocabulary.SkosInScheme);
        var link = mapping.TriplesMaps.Single(map => map.Id == "PlaylistTrack");
        link.Subject.ToR2rml(mapping.DataNamespace).ShouldBe("https://example.org/kg/data/Playlist/{\"PlaylistId\"}");
        link.PredicateObjects.Single().Template!.ClassId.ShouldBe("Track");
        var reverse = mapping.TriplesMaps.Single(map => map.Id.EndsWith(".reverse", StringComparison.Ordinal));
        reverse.Subject.ClassId.ShouldBe("Artist");
        reverse.PredicateObjects.Single().Template!.ClassId.ShouldBe("Album");
    }

    [Fact]
    public void Tables_without_a_key_use_rowid_in_a_view()
    {
        var schema = new SchemaModel([new TableInfo("Log", [new ColumnInfo("Message", "TEXT", true, 0, false)], 3)], []);
        var ontology = OntologyBuilder.Build(schema, null, BaseIri);

        var map = MappingBuilder.Build(schema, GuidedSessionState.Start(), ontology).TriplesMaps.Single();

        map.IsView.ShouldBeTrue();
        map.Sql.ShouldBe("SELECT rowid AS \"rowid\", \"Message\" FROM \"Log\"");
        map.Subject.Columns.ShouldBe(["rowid"]);
    }

    [Fact]
    public void Shapes_separate_declared_rules_from_rules_inferred_from_data()
    {
        var schema = new SchemaModel(
            [new TableInfo("Customer", [new ColumnInfo("Id", "INTEGER", false, 1, true), new ColumnInfo("Email", "TEXT", true, 0, true), new ColumnInfo("Credit", "REAL", true, 0, false)], 100)],
            []);
        var profiles = new[]
        {
            new TableProfile("Customer", 100, [
                new ColumnProfile("Id", 0, 100, "1", "100", [], ValuePattern.NumericId),
                new ColumnProfile("Email", 0.03, 97, null, null, [], ValuePattern.Email),
                new ColumnProfile("Credit", 0.5, 40, "0", "900", [], ValuePattern.None),
            ]),
        };
        var ontology = OntologyBuilder.Build(schema, null, BaseIri);

        var shape = ShapeBuilder.Build(schema, profiles, ontology).NodeShapes.Single();

        shape.TargetClassIri.ShouldBe(BaseIri + "Customer");
        shape.Constraints.Select(constraint => (constraint.SourceColumn, constraint.Source, constraint.Severity)).ShouldBe(
        [
            ("Id", ConstraintSource.NotNull, ShapeSeverity.Violation),
            ("Id", ConstraintSource.DeclaredType, ShapeSeverity.Violation),
            ("Email", ConstraintSource.DeclaredType, ShapeSeverity.Violation),
            ("Email", ConstraintSource.Unique, ShapeSeverity.Violation),
            ("Email", ConstraintSource.ProfileUsuallyFilled, ShapeSeverity.Warning),
            ("Email", ConstraintSource.ProfilePattern, ShapeSeverity.Warning),
            ("Credit", ConstraintSource.DeclaredType, ShapeSeverity.Violation),
            ("Credit", ConstraintSource.ProfileNonNegative, ShapeSeverity.Info),
        ]);
        shape.Constraints[4].FilledShare!.Value.ShouldBe(0.97, 1e-9);
        shape.Constraints.Where(constraint => constraint.InferredFromData).Select(constraint => constraint.Id).ShouldBe(["Customer.05", "Customer.06", "Customer.08"]);
        ShapeBuilder.Build(schema, profiles, ontology).Find("Customer.06").Constraint!.Pattern.ShouldNotBeNull();
        ShapeBuilder.Build(schema, profiles, ontology).Find("nope").Constraint.ShouldBeNull();
    }

    [Fact]
    public void Enumeration_shapes_target_their_members_through_the_key_and_relationships_check_the_class()
    {
        var state = Answers.With(
            Answers.Decided(GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Enumeration)),
            Answers.Decided(GuidedStepKind.DefineRelationships, "Track.GenreId", Answers.Relationship("hasGenre", [PropertyCharacteristic.Functional])));
        var ontology = OntologyBuilder.Build(MusicSchema.Schema, state, BaseIri);

        var shapes = ShapeBuilder.Build(MusicSchema.Schema, [], ontology);

        shapes.NodeShapes.Single(shape => shape.ClassId == "Genre").TargetSubjectsOfIri.ShouldBe(BaseIri + "Genre.GenreId");
        var track = shapes.NodeShapes.Single(shape => shape.ClassId == "Track").Constraints;
        track.ShouldContain(constraint => constraint.Source == ConstraintSource.ForeignKey && constraint.ClassIri == RdfVocabulary.SkosConcept);
        track.ShouldContain(constraint => constraint.Source == ConstraintSource.Functional && constraint.MaxCount == 1);
    }

    [Fact]
    public void Metrics_and_value_classes_become_part_of_the_ontology()
    {
        var metric = new MetricValue("Lines", "Order lines.", "OrderLine", "COUNT(OrderLine.Quantity)", MetricFormat.Number, 90);
        var state = Answers.With(
            Answers.Decided(GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Enumeration)),
            Answers.Decided(GuidedStepKind.DefineRelationships, "Track.GenreId", new DecisionValue(Relationship: new RelationshipValue("hasGenre", RelationshipDirection.Forward, [], false, null, DefineValueClasses: true))),
            Answers.Decided(GuidedStepKind.DefineMetrics, "lines", new DecisionValue(Metric: metric)));
        var members = new Dictionary<string, IReadOnlyList<EnumerationMember>>(StringComparer.OrdinalIgnoreCase) { ["Genre"] = [new("1", "Rock"), new("2", "Jazz")] };

        var ontology = OntologyBuilder.Build(MusicSchema.Schema, state, BaseIri, members);

        var built = ontology.Metrics.Single();
        (built.Id, built.GrainClassId, built.Value, built.Format).ShouldBe(("metric.lines", "OrderLine", 90d, MetricFormat.Number));
        built.UsesPropertyIds.ShouldBe(["OrderLine.Quantity"]);
        ontology.ValueClasses!.Select(valueClass => (valueClass.Id, valueClass.Label, valueClass.ValueIri)).ShouldBe(
        [
            ("TrackRock", "Track (Rock)", "https://example.org/kg/data/Genre/1"),
            ("TrackJazz", "Track (Jazz)", "https://example.org/kg/data/Genre/2"),
        ]);
        OntologyBuilder.Build(MusicSchema.Schema, state, BaseIri).ValueClasses.ShouldBeEmpty();
    }

    [Fact]
    public void Value_class_iris_have_no_brackets_or_spaces()
    {
        var state = Answers.With(
            Answers.Decided(GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Enumeration)),
            Answers.Decided(GuidedStepKind.NameConcepts, "Track", Answers.Name("Music track")),
            Answers.Decided(GuidedStepKind.DefineRelationships, "Track.GenreId", new DecisionValue(Relationship: new RelationshipValue("hasGenre", RelationshipDirection.Forward, [], false, null, DefineValueClasses: true))));
        var members = new Dictionary<string, IReadOnlyList<EnumerationMember>>(StringComparer.OrdinalIgnoreCase) { ["Genre"] = [new("1", "Rock & roll (live)"), new("2", "in maintenance")] };

        var valueClasses = OntologyBuilder.Build(MusicSchema.Schema, state, BaseIri, members).ValueClasses!;

        valueClasses.Select(valueClass => valueClass.Id).ShouldBe(["MusicTrackRockRollLive", "MusicTrackInMaintenance"]);
        valueClasses.Select(valueClass => valueClass.Label).ShouldBe(["Music track (Rock & roll (live))", "Music track (in maintenance)"]);
        valueClasses.ShouldAllBe(valueClass => !valueClass.Id.Contains(' ') && !valueClass.Id.Contains('(') && !valueClass.Id.Contains(')'));
    }
}
