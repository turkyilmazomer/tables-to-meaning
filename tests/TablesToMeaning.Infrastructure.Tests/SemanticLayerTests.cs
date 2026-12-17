using System.Text.Json;
using System.Text.RegularExpressions;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Querying;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Interchange;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Infrastructure.Semantics;
using TablesToMeaning.Infrastructure.Sqlite;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests;

/// <summary>The exports for other semantic layers (Apache Ossie, Wren AI) and the comparison built from them.</summary>
public sealed class SemanticLayerTests
{
    private static readonly SemanticModelWriter Writer = new();

    [Fact]
    public async Task The_aero_ossie_model() => await Verify(Writer.ToOssieYaml((await BuildAsync(SampleDatabases.Aero)).Ossie), extension: "yaml");

    [Fact]
    public async Task The_aero_wren_manifest() => await Verify(Writer.ToMdlJson((await BuildAsync(SampleDatabases.Aero)).Manifest), extension: "json");

    [Fact]
    public async Task The_northwind_ossie_model_quotes_table_names_with_spaces() =>
        await Verify(Writer.ToOssieYaml((await BuildAsync(SampleDatabases.Northwind)).Ossie), extension: "yaml");

    [Theory]
    [MemberData(nameof(SampleDatabases.All), MemberType = typeof(SampleDatabases))]
    public async Task Every_name_is_unique_and_every_join_refers_to_real_fields(string sampleId)
    {
        var (kg, ossie, manifest, _) = await BuildAsync(sampleId);

        ossie.Datasets.Count.ShouldBe(kg.Schema.Schema.Tables.Count);
        ossie.Datasets.Select(dataset => dataset.Name).ShouldBeUnique();
        ossie.Relationships.Select(relationship => relationship.Name).ShouldBeUnique();
        var fields = ossie.Datasets.ToDictionary(dataset => dataset.Name, dataset => dataset.Fields.Select(field => field.Name).ToHashSet(StringComparer.Ordinal));
        ossie.Relationships.ShouldAllBe(relationship => relationship.FromColumns.All(fields[relationship.From].Contains) && relationship.ToColumns.All(fields[relationship.To].Contains));
        manifest.Models.ShouldAllBe(model => model.Columns.Select(column => column.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == model.Columns.Count);
        ossie.Metrics.Count.ShouldBe(kg.Ontology.Metrics.Count);
        manifest.Cubes.Sum(cube => cube.Measures.Count).ShouldBe(kg.Ontology.Metrics.Count);
    }

    [Theory]
    [MemberData(nameof(SampleDatabases.All), MemberType = typeof(SampleDatabases))]
    public async Task Every_element_is_found_once_in_each_file_that_keeps_it(string sampleId)
    {
        var (kg, ossie, manifest, elements) = await BuildAsync(sampleId);
        var ossieText = Writer.ToOssieYaml(ossie);
        var texts = new Dictionary<LayerKind, string>
        {
            [LayerKind.Schema] = SchemaDdl.Write(kg.Schema.Schema),
            [LayerKind.Owl] = new RdfExporter().Ontology(kg.Ontology, RdfFormat.Turtle, provenance: false),
            [LayerKind.Ossie] = ossieText,
            [LayerKind.Nvidia] = ossieText,
            [LayerKind.Wren] = Writer.ToMdlJson(manifest),
        };

        foreach (var element in elements)
        {
            element.Layers.Count.ShouldBe(Enum.GetValues<LayerKind>().Length, element.Id);
            foreach (var (layer, cell) in element.Layers)
            {
                (cell.Anchor is null).ShouldBe(cell.Support == LayerSupport.Lost, $"{element.Id} {layer}");
                if (cell.Anchor is { } anchor)
                {
                    Regex.Count(texts[layer], $"^ *{Regex.Escape(anchor)}(?![A-Za-z0-9_])", RegexOptions.Multiline, TimeSpan.FromSeconds(5)).ShouldBe(1, $"{element.Id} {layer}: {anchor}");
                }
            }
        }
    }

    [Fact]
    public async Task The_comparison_says_what_each_layer_loses()
    {
        var (_, _, _, elements) = await BuildAsync(SampleDatabases.Aero);

        Cell("CRW_MBR.reportsToChain", LayerKind.Owl).Support.ShouldBe(LayerSupport.Kept);
        Cell("CRW_MBR.reportsToChain", LayerKind.Ossie).Support.ShouldBe(LayerSupport.Lost);
        Cell("metric.on-time-performance", LayerKind.Schema).Support.ShouldBe(LayerSupport.Lost);
        Cell("metric.on-time-performance", LayerKind.Owl).Support.ShouldBe(LayerSupport.Partial);
        Cell("metric.on-time-performance", LayerKind.Wren).Support.ShouldBe(LayerSupport.Kept);
        Cell("metric.load-factor", LayerKind.Ossie).Reason.ShouldBe("metricAcrossTables");
        Cell("FLT_LEG", LayerKind.Nvidia).Reason.ShouldBe("synonymsDropped");

        // Two relationships from a flight to an airport: NVIDIA's importer keeps one join path.
        new[] { Cell("FLT.departsFrom", LayerKind.Nvidia).Reason, Cell("FLT.arrivesAt", LayerKind.Nvidia).Reason }.Order(StringComparer.Ordinal).ShouldBe(["secondJoin", "unnamedJoin"]);

        LayerCell Cell(string id, LayerKind layer) => elements.Single(element => element.Id == id).Layers[layer];
    }

    [Theory]
    [InlineData("northwind", "Customers", "tableOnly")]
    [InlineData("northwind", "Categories", "codeName")]
    [InlineData("northwind", "Order Details", "codeName")]
    [InlineData("chinook", "InvoiceLine", "tableOnly")]
    [InlineData("chinook", "MediaType", "codeName")]
    [InlineData("aero", "FLT_LEG", "codeName")]
    public async Task A_table_name_counts_as_readable_when_it_spells_the_concept(string sample, string table, string reason)
    {
        var (_, _, _, elements) = await BuildAsync(sample);

        elements.Single(element => element.Source == table && element.Kind is LayerElementKind.Concept or LayerElementKind.ValueList).Layers[LayerKind.Schema].Reason.ShouldBe(reason);
    }

    [Fact]
    public async Task A_metric_that_has_no_portable_form_is_left_out_and_reported()
    {
        var kg = await SampleKnowledgeGraph.GetAsync(SampleDatabases.Aero);
        var metric = kg.Ontology.Metrics[0] with { SqlExpression = "SUM(CASE WHEN strftime('%Y', FLT_LEG.LEG_DT) = '2026' THEN 1 ELSE 0 END)" };
        var ontology = kg.Ontology with { Metrics = [metric] };

        var ossie = OssieBuilder.Build(kg.Schema.Schema, kg.Schema.Profiles, kg.State, ontology, "aero");
        var elements = LayerComparison.Build(kg.Schema.Schema, ontology, ossie, MdlBuilder.Build(kg.Schema.Schema, kg.State, ontology, "aero"));

        ossie.Metrics.ShouldBeEmpty();
        elements.Single(element => element.Kind == LayerElementKind.Metric).Layers[LayerKind.Ossie].ShouldBe(new LayerCell(LayerSupport.Lost, "notPortable", null));
    }

    [Fact]
    public async Task A_database_without_decisions_exports_with_names_from_its_columns()
    {
        var kg = await SampleKnowledgeGraph.GetAsync(SampleDatabases.Aero);
        var state = GuidedSessionState.Start();
        var ontology = OntologyBuilder.Build(kg.Schema.Schema, state, "https://example.org/");

        var ossie = OssieBuilder.Build(kg.Schema.Schema, kg.Schema.Profiles, state, ontology, "database");

        ossie.Metrics.ShouldBeEmpty();
        ossie.Relationships.Select(relationship => relationship.Name).ShouldContain("flt_dep_stn_ref");
    }

    [Theory]
    [InlineData("Flight Leg", "flight_leg")]
    [InlineData("InvoiceLine", "invoice_line")]
    [InlineData("Müşteri Siparişi", "musteri_siparisi")]
    [InlineData("2024 Orders", "_2024_orders")]
    [InlineData("→", "_")]
    public void Names_are_snake_case_ascii(string label, string expected) => LayerNames.Snake(label).ShouldBe(expected);

    [Theory]
    [InlineData("flight_leg", "flight_leg")]
    [InlineData("yes", "\"yes\"")]
    [InlineData("2024", "\"2024\"")]
    [InlineData("a: b", "\"a: b\"")]
    [InlineData("On-Time Departure (D15)", "On-Time Departure (D15)")]
    [InlineData("ends with a dash -", "\"ends with a dash -\"")]
    [InlineData("line\nbreak", "\"line\\nbreak\"")]
    public void Texts_yaml_would_read_differently_are_quoted(string value, string expected) => YamlText.Scalar(value).ShouldBe(expected);

    /// <summary>The numbers on the start page come from the sample and its stored answers.</summary>
    [Fact]
    public async Task The_start_page_numbers_match_the_aero_sample()
    {
        var path = Path.Combine(RepositoryPaths.Root, "web", "src", "landing", "onTime.json");
        var shown = JsonDocument.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).RootElement;
        var below = shown.GetProperty("onTimeBelowMinute").EnumerateArray().Select(value => value.GetInt64()).ToList();
        var counts = await RowsAsync($"SELECT COUNT(*), {string.Join(", ", below.Select((_, index) => $"SUM(CASE WHEN DLY_MIN < {index + 1} THEN 1 ELSE 0 END)"))} FROM FLT_LEG");

        counts[0][0].ShouldBe(shown.GetProperty("legs").GetInt64());
        counts[0].Skip(1).ShouldBe(below.Cast<object?>());

        // The airline with the best rate is one and the same from the certified 15 minutes up to the change, another after it.
        var change = shown.GetProperty("leaderChangesFrom").GetInt32();
        var certified = await LeaderAsync(15);
        (await LeaderAsync(change - 1)).ShouldBe(certified);
        (await LeaderAsync(change)).ShouldNotBe(certified);
        (await LeaderAsync(below.Count)).ShouldNotBe(certified);

        static async Task<object?> LeaderAsync(int minutes) =>
            (await RowsAsync($"SELECT FLT.ARL_CD FROM FLT_LEG JOIN FLT ON FLT.FLT_NO = FLT_LEG.FLT_NO GROUP BY 1 ORDER BY AVG(CASE WHEN DLY_MIN < {minutes} THEN 1.0 ELSE 0 END) DESC LIMIT 1"))[0][0];
    }

    private static async Task<IReadOnlyList<IReadOnlyList<object?>>> RowsAsync(string sql)
    {
        var result = await new SqliteGuardedExecutor().ExecuteAsync(
            RepositoryPaths.SampleDatabase(SampleDatabases.Aero), sql, new GuardPolicy(["FLT", "FLT_LEG"], TimeSpan.FromSeconds(5), 1), TestContext.Current.CancellationToken);
        result.Message.ShouldBeNull();
        return result.Rows;
    }

    private static async Task<(SampleKnowledgeGraph Kg, OssieModel Ossie, MdlManifest Manifest, IReadOnlyList<LayerElement> Elements)> BuildAsync(string sampleId)
    {
        var kg = await SampleKnowledgeGraph.GetAsync(sampleId);
        var ossie = OssieBuilder.Build(kg.Schema.Schema, kg.Schema.Profiles, kg.State, kg.Ontology, sampleId);
        var manifest = MdlBuilder.Build(kg.Schema.Schema, kg.State, kg.Ontology, sampleId);
        return (kg, ossie, manifest, LayerComparison.Build(kg.Schema.Schema, kg.Ontology, ossie, manifest));
    }
}
