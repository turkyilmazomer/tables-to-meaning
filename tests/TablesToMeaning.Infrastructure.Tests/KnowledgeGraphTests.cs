using System.Globalization;
using System.Text;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Mapping;
using TablesToMeaning.Domain.Shapes;
using TablesToMeaning.Infrastructure.Semantics;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using VDS.RDF;
using VDS.RDF.Parsing;

namespace TablesToMeaning.Infrastructure.Tests;

/// <summary>The knowledge graphs of the bundled samples after following their walkthroughs (PLAN.md M4 acceptance).</summary>
public sealed class KnowledgeGraphTests
{
    private const string Chinook = "https://example.org/tables-to-meaning/chinook/";

    [Theory]
    [InlineData(SampleDatabases.Chinook, 79_151, 8_715, 7, 5, 0)]
    [InlineData(SampleDatabases.Northwind, 34_513, 49, 8, 3, 0)]
    [InlineData(SampleDatabases.Aero, 32_275, 7_200, 224, 152, 60)]
    public async Task Materializes_and_infers_the_expected_triples(string sampleId, int asserted, int inverses, int subProperties, int transitive, int valueClasses)
    {
        var graph = await SampleKnowledgeGraph.GetAsync(sampleId);

        graph.Asserted.Triples.Count.ShouldBe(asserted);
        graph.Asserted.Truncated.ShouldBeFalse();
        graph.InferredBy(InferenceRules.InverseOf).Count().ShouldBe(inverses);
        graph.InferredBy(InferenceRules.SubPropertyOf).Count().ShouldBe(subProperties);
        graph.InferredBy(InferenceRules.Transitive).Count().ShouldBe(transitive);
        graph.InferredBy(InferenceRules.HasValueClass).Count().ShouldBe(valueClasses);
        graph.Reasoning.Truncated.ShouldBeFalse();
        (graph.Asserted.Triples.Count + graph.Reasoning.Inferred.Count).ShouldBeLessThan((int)KnowledgeGraphSettings.DefaultMaxTriples);
    }

    [Fact]
    public async Task Marking_reports_to_as_a_chain_infers_the_indirect_reporting_line_and_explains_it()
    {
        var graph = await SampleKnowledgeGraph.GetAsync(SampleDatabases.Chinook);
        var chain = Chinook + "Employee.reportsToChain";

        var laura = graph.Reasoning.Inferred.Single(inference => inference.Triple == new GraphTriple(Chinook + "data/Employee/8", chain, GraphTerm.Iri(Chinook + "data/Employee/1")));

        laura.RuleId.ShouldBe(InferenceRules.Transitive);
        laura.Parameters["property"].ShouldBe(chain);
        laura.Premises.Select(premise => (premise.Triple.Subject, premise.Triple.Value.Value, premise.Origin, premise.RuleId)).ShouldBe(
        [
            (Chinook + "data/Employee/8", Chinook + "data/Employee/6", TripleOrigin.Inferred, InferenceRules.SubPropertyOf),
            (Chinook + "data/Employee/6", Chinook + "data/Employee/1", TripleOrigin.Inferred, InferenceRules.SubPropertyOf),
            (chain, RdfVocabulary.Owl + "TransitiveProperty", TripleOrigin.Ontology, null),
        ]);
        var direct = graph.Reasoning.Inferred.Single(inference => inference.Id == laura.Premises[0].Id);
        direct.Premises.Select(premise => premise.Origin).ShouldBe([TripleOrigin.Asserted, TripleOrigin.Ontology]);
        direct.Premises[0].Triple.Predicate.ShouldBe(Chinook + "Employee.reportsTo");
    }

    [Fact]
    public async Task Chinook_has_one_finding_and_Northwind_fifty_one_warnings()
    {
        var chinook = await SampleKnowledgeGraph.GetAsync(SampleDatabases.Chinook);
        var northwind = await SampleKnowledgeGraph.GetAsync(SampleDatabases.Northwind);

        var chinookReport = QualityReportBuilder.Build(chinook.Shapes, chinook.Ontology, chinook.Validation.Findings, false);
        var northwindReport = QualityReportBuilder.Build(northwind.Shapes, northwind.Ontology, northwind.Validation.Findings, false);

        chinookReport.Groups.Single().ShouldSatisfyAllConditions(
            group => group.Column.ShouldBe("Phone"),
            group => group.Rows.Single().Key.ShouldBe("45"),
            group => group.Severity.ShouldBe(ShapeSeverity.Warning),
            group => group.InferredFromData.ShouldBeTrue());
        northwindReport.Violations.ShouldBe(0);
        northwindReport.Warnings.ShouldBe(51);
        northwindReport.Groups.Select(group => (group.Column, group.Count)).ShouldBe(
        [
            ("Address", 2), ("City", 2), ("Country", 2), ("Phone", 2), ("PostalCode", 3), ("ShipPostalCode", 19), ("ShippedDate", 21),
        ]);
        northwindReport.Groups.ShouldAllBe(group => group.Source == ConstraintSource.ProfileUsuallyFilled);
        northwindReport.Groups[0].Rows.Select(row => row.Key).ShouldBe(["VALON", "Val2 "]);
    }

    [Fact]
    public async Task Aero_sorts_aircraft_into_the_status_classes()
    {
        var graph = await SampleKnowledgeGraph.GetAsync(SampleDatabases.Aero);
        const string aero = "https://example.org/tables-to-meaning/aero/";

        graph.Ontology.ValueClasses!.Select(valueClass => valueClass.Label).ShouldBe(["Aircraft (Active)", "Aircraft (In maintenance)", "Aircraft (Retired)", "Aircraft (Stored)"]);
        graph.InferredBy(InferenceRules.HasValueClass)
            .GroupBy(inference => inference.Triple.Value.Value)
            .ToDictionary(group => group.Key[aero.Length..], group => group.Count())
            .ShouldBe(new Dictionary<string, int> { ["AircraftActive"] = 46, ["AircraftInMaintenance"] = 9, ["AircraftRetired"] = 1, ["AircraftStored"] = 4 }, ignoreOrder: true);
        graph.Ontology.ValueClasses!.Select(valueClass => valueClass.Id).ShouldBe(["AircraftActive", "AircraftInMaintenance", "AircraftRetired", "AircraftStored"]);
        graph.Ontology.ValueClasses!.ShouldAllBe(valueClass => System.Text.RegularExpressions.Regex.IsMatch(valueClass.Id, "^[A-Za-z][A-Za-z0-9]*$"));
    }

    [Fact]
    public async Task The_instances_view_shows_the_reporting_line()
    {
        var graph = await SampleKnowledgeGraph.GetAsync(SampleDatabases.Chinook);

        var employees = InstanceIndexBuilder.Build(graph.Ontology, graph.Asserted.Triples, graph.Reasoning.Inferred).Classes.Single(instances => instances.ClassId == "Employee");

        employees.Total.ShouldBe(8);
        employees.Nodes.Select(node => node.Label).ShouldBe(["Andrew Adams", "Nancy Edwards", "Jane Peacock", "Margaret Park", "Steve Johnson", "Michael Mitchell", "Robert King", "Laura Callahan"]);
        employees.Edges.Count(edge => !edge.Inferred).ShouldBe(7);
        employees.Edges.Count(edge => edge.Inferred).ShouldBe(12);
        employees.Edges.Where(edge => edge.Inferred).Select(edge => edge.PropertyLabel).Distinct().ShouldBe(["reportsToChain"]);
    }

    [Fact]
    public async Task ChinookMapping()
    {
        var graph = await SampleKnowledgeGraph.GetAsync(SampleDatabases.Chinook);
        await Verify(new R2rmlWriter().ToTurtle(graph.Mapping), extension: "ttl");
    }

    [Fact]
    public async Task ChinookShapes()
    {
        var graph = await SampleKnowledgeGraph.GetAsync(SampleDatabases.Chinook);
        await Verify(new ShaclWriter().ToTurtle(graph.Shapes), extension: "ttl");
    }

    [Fact]
    public async Task NorthwindShapes()
    {
        var graph = await SampleKnowledgeGraph.GetAsync(SampleDatabases.Northwind);
        await Verify(new ShaclWriter().ToTurtle(graph.Shapes), extension: "ttl");
    }

    [Fact]
    public async Task NorthwindQualityReport()
    {
        var graph = await SampleKnowledgeGraph.GetAsync(SampleDatabases.Northwind);
        var report = QualityReportBuilder.Build(graph.Shapes, graph.Ontology, graph.Validation.Findings, false);
        var text = new StringBuilder();
        foreach (var group in report.Groups)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{group.Severity} {group.Table}.{group.Column} {group.Source} filled {group.FilledShare:P1}: {group.Count} ({string.Join(", ", group.Rows.Take(5).Select(row => row.Key))})");
        }

        await Verify(text.ToString());
    }

    [Fact]
    public async Task The_r2rml_turtle_describes_exactly_the_mapping_the_materializer_runs()
    {
        var graph = await SampleKnowledgeGraph.GetAsync(SampleDatabases.Chinook);
        var parsed = new Graph();
        new TurtleParser().Load(parsed, new StringReader(new R2rmlWriter().ToTurtle(graph.Mapping)));
        const string rr = "http://www.w3.org/ns/r2rml#";

        var maps = parsed.GetTriplesWithPredicateObject(parsed.CreateUriNode(new Uri(RdfVocabulary.Type)), parsed.CreateUriNode(new Uri(rr + "TriplesMap"))).Count();
        var templates = parsed.GetTriplesWithPredicate(parsed.CreateUriNode(new Uri(rr + "template"))).Select(triple => ((ILiteralNode)triple.Object).Value).ToHashSet();

        maps.ShouldBe(graph.Mapping.TriplesMaps.Count);
        graph.Mapping.TriplesMaps.Select(map => map.Subject.ToR2rml(graph.Mapping.DataNamespace)).ShouldAllBe(template => templates.Contains(template));
        graph.Mapping.TriplesMaps.SelectMany(map => map.PredicateObjects).Count().ShouldBe(parsed.GetTriplesWithPredicate(parsed.CreateUriNode(new Uri(rr + "predicateObjectMap"))).Count());
        graph.Mapping.TriplesMaps.Single(map => map.Id == "Employee").ShouldSatisfyAllConditions(
            map => map.IsView.ShouldBeTrue(),
            map => map.PredicateObjects.ShouldContain(objectMap => objectMap.Kind == ObjectMapKind.Template && objectMap.PredicateIri == Chinook + "Employee.reportsTo"));
    }
}
