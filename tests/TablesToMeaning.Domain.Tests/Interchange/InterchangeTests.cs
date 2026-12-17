using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Interchange;
using TablesToMeaning.Domain.Metrics;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Domain.Tests.Fixtures;

namespace TablesToMeaning.Domain.Tests.Interchange;

/// <summary>How decisions become models for other semantic layers, on a small schema with every kind of element.</summary>
public sealed class InterchangeTests
{
    private const string BaseIri = "https://example.org/music/";

    private static readonly GuidedSessionState State = Answers.With(
        Answers.Decided(GuidedStepKind.ClassifyTables, "PlaylistTrack", Answers.Role(TableRole.LinkTable)),
        Answers.Decided(GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Enumeration)),
        Answers.Decided(GuidedStepKind.NameConcepts, "OrderLine", Answers.Name("Order Item", "Line")),
        Answers.Decided(GuidedStepKind.DefineRelationships, "OrderLine.OrderId", Answers.Relationship("partOf")),
        Answers.Decided(GuidedStepKind.DefineRelationships, "Employee.ReportsTo", Answers.Relationship("reportsTo", chain: true)),
        Answers.Decided(GuidedStepKind.DefineRelationships, "PlaylistTrack", Answers.Relationship("contains", inverse: "inPlaylist")),
        Metric("units", "SUM(OrderLine.Quantity)"),
        Metric("rows", "COUNT( * )"),
        Metric("genres", "COUNT(DISTINCT Track.GenreId)"),
        Metric("recent", "SUM(CASE WHEN strftime('%Y', 'now') = '2026' THEN OrderLine.Quantity ELSE 0 END)"),
        Metric("broken", "SUM(Employee.ReportsTo)"));

    private static readonly OntologyModel Ontology = OntologyBuilder.Build(MusicSchema.Schema, State, BaseIri);

    private static readonly OssieModel Ossie = OssieBuilder.Build(
        MusicSchema.Schema,
        [new TableProfile("Album", 30, [new ColumnProfile("Title", 0, 30, null, null, [], ValuePattern.Date)])],
        State,
        Ontology,
        "My Music");

    private static readonly MdlManifest Manifest = MdlBuilder.Build(MusicSchema.Schema, State, Ontology, "My Music");

    [Fact]
    public void Ossie_datasets_take_the_business_name_and_point_to_the_table()
    {
        var item = Ossie.Datasets.Single(dataset => dataset.Name == "order_item");

        Ossie.Name.ShouldBe("my_music");
        item.Source.ShouldBe("my_music.main.OrderLine");
        item.PrimaryKey.ShouldBe(["OrderId", "TrackId"]);
        item.Synonyms.ShouldBe(["Order Item", "Line"]);
        Ossie.Datasets.Single(dataset => dataset.Name == "playlist_track").Description.ShouldBe("Link table: Playlist contains Track (many to many).");
        Ossie.Datasets.Single(dataset => dataset.Name == "orders").Fields.Single(field => field.Name == "PlacedAt").Datatype.ShouldBe("DateTime");
        Ossie.Datasets.Single(dataset => dataset.Name == "album").Fields.Single(field => field.Name == "Title").IsTime.ShouldBeTrue();
    }

    [Fact]
    public void Joins_carry_the_relationship_name_or_the_column_when_nobody_named_it()
    {
        Ossie.Relationships.Single(join => join.Name == "order_item_part_of").Instructions.ShouldBe("Order Item partOf Orders.");
        Ossie.Relationships.Single(join => join.Name == "playlist_track_track_id_ref").Instructions.ShouldBe("playlist_track references track.");
        Ossie.Relationships.Single(join => join.Name == "employee_reports_to").Instructions.ShouldContain("recursive query");
    }

    [Fact]
    public void Ossie_metrics_name_their_datasets_and_tie_joined_columns_to_the_grain()
    {
        Ossie.Metrics.Select(metric => metric.Name).ShouldBe(["units", "rows", "genres"], "a metric that is not portable or cannot be joined is left out");
        Ossie.Metrics[0].Sql.ShouldBe("SUM(order_item.Quantity)");
        Ossie.Metrics[0].JoinPath.ShouldBeEmpty();
        Ossie.Metrics[1].Sql.ShouldBe("COUNT(order_item.OrderId)");
        Ossie.Metrics[2].Sql.ShouldBe("COUNT(DISTINCT CASE WHEN order_item.OrderId IS NOT NULL THEN track.GenreId END)");
        Ossie.Metrics[2].JoinPath.ShouldBe(["order_item", "track"]);
    }

    [Fact]
    public void Wren_measures_read_joined_columns_through_the_certified_joins()
    {
        var item = Manifest.Models.Single(model => model.Name == "order_item");
        var cube = Manifest.Cubes.ShouldHaveSingleItem();

        Manifest.Database.ShouldBe("my_music");
        Manifest.LayoutVersion.ShouldBe(3, "the schema has composite keys");
        item.Description.ShouldBe("Order Item. Also called: Line.");
        item.Columns.Single(column => column.Name == "track_genre_id").Expression.ShouldBe("track_id_ref.GenreId");
        cube.Measures.Select(measure => measure.Name).ShouldBe(["units", "rows", "genres", "recent"]);
        cube.Measures[2].Expression.ShouldBe("COUNT(DISTINCT track_genre_id)");
        Manifest.Relationships.Single(join => join.Name == "order_item_part_of").Condition.ShouldBe("order_item.OrderId = orders.OrderId");
        Manifest.Models.Single(model => model.Name == "playlist_track").Description.ShouldBe("Link table: Playlist contains Track (many to many).");
    }

    [Fact]
    public void The_comparison_follows_every_element_through_every_layer()
    {
        var ontology = Ontology with { ValueClasses = [new OntValueClass("TrackRock", "Track (Rock)", "Track", "Track.hasGenre", BaseIri + "data/Genre/1", Provenance.Direct(new Evidence("test", "test")))] };
        var elements = LayerComparison.Build(MusicSchema.Schema, ontology, Ossie, Manifest);

        Reasons("OrderLine").ShouldBe(["codeName", "concept", "named", "synonymsDropped", "named"]);
        Reasons("Album").ShouldBe(["tableOnly", "concept", "nameOnly", "nameOnly", "nameOnly"]);
        Reasons("Genre").ShouldBe(["tableOnly", "valueList", "listAsTable", "listAsTable", "listAsTable"]);
        Reasons("OrderLine.partOf").ShouldBe(["declaredKey", "relationship", "join", "unnamedJoin", "join"]);
        Reasons("Playlist.contains").ShouldBe(["linkTable", "manyToMany", "twoJoins", "twoJoins", "twoJoins"]);
        Reasons("Employee.reportsToChain").ShouldBe(["noChain", "chain", "noChain", "noChain", "noChain"]);
        Reasons("TrackRock").ShouldBe(["noValueClass", "valueClass", "noValueClass", "noValueClass", "noValueClass"]);
        Reasons("metric.units").ShouldBe(["noMetric", "metricStored", "metric", "metricImported", "measure"]);
        Reasons("metric.genres").ShouldBe(["noMetric", "metricStored", "metricAcrossTables", "metricImported", "measure"]);
        Reasons("metric.recent").ShouldBe(["noMetric", "metricStored", "notPortable", "notPortable", "measure"]);
        Reasons("metric.broken").ShouldBe(["noMetric", "metricStored", "notPortable", "notPortable", "notPortable"]);

        IEnumerable<string> Reasons(string id) => elements.Single(element => element.Id == id).Layers.OrderBy(pair => pair.Key).Select(pair => pair.Value.Reason);
    }

    [Fact]
    public void Nvidia_keeps_the_join_with_the_most_columns_between_two_tables()
    {
        string[] columns = ["OrderId", "TrackId"];
        var wide = new ForeignKeyInfo(ForeignKeyInfo.CreateId("OrderLine", columns, "Orders", columns), "OrderLine", columns, "Orders", columns,
            Provenance.Direct(new Evidence("declared-foreign-key", "declared")));
        var schema = MusicSchema.Schema with { ForeignKeys = [.. MusicSchema.Schema.ForeignKeys, wide] };
        var ontology = OntologyBuilder.Build(schema, State, BaseIri);

        var elements = LayerComparison.Build(schema, ontology, OssieBuilder.Build(schema, [], State, ontology, "My Music"), MdlBuilder.Build(schema, State, ontology, "My Music"));

        elements.Single(element => element.Source == wide.Id).Layers[LayerKind.Nvidia].Reason.ShouldBe("unnamedJoin");
        elements.Single(element => element.Id == "OrderLine.partOf").Layers[LayerKind.Nvidia].Reason.ShouldBe("secondJoin");
    }

    [Theory]
    [InlineData("SUM(A.B) / COUNT(*)", "SUM(<A|B>) / COUNT(*)")]
    [InlineData("SUM(\"Order Details\".\"Unit \"\"P\"\"\")", "SUM(<Order Details|Unit \"P\">)")]
    [InlineData("SUM([Order Details].Qty)", "SUM(<Order Details|Qty>)")]
    [InlineData("CASE WHEN A.B = 'x.y''s' THEN 1.5 END", "CASE WHEN <A|B> = 'x.y''s' THEN 1.5 END")]
    [InlineData("'never closed", "'never closed")]
    public void References_are_rewritten_and_everything_else_is_kept(string expression, string expected) =>
        MetricExpressionRewriter.Rewrite(expression, (table, column) => $"<{table}|{column}>").ShouldBe(expected);

    [Fact]
    public void Names_stay_unique_when_labels_collide()
    {
        var state = Answers.With(
            Answers.Decided(GuidedStepKind.NameConcepts, "Album", Answers.Name("Şarkı")),
            Answers.Decided(GuidedStepKind.NameConcepts, "Track", Answers.Name("Sarki")));
        var names = new LayerNames(MusicSchema.Schema, OntologyBuilder.Build(MusicSchema.Schema, state, BaseIri));

        names.Of("Album").ShouldBe("sarki");
        names.Of("Track").ShouldBe("sarki_2");
    }

    private static Decision Metric(string id, string expression) =>
        Answers.Decided(GuidedStepKind.DefineMetrics, id, new DecisionValue(Metric: new MetricValue(id, "What it means.", "OrderLine", expression, MetricFormat.Number)));
}
