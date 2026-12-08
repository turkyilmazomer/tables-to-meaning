using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Guided.Rules;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Mapping;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Shapes;
using TablesToMeaning.Infrastructure.Semantics;
using TablesToMeaning.Infrastructure.Sqlite;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests;

/// <summary>Materializer, reasoner rules, SHACL findings on dirty data, metric values and enumeration members.</summary>
public sealed class KnowledgeGraphPartsTests
{
    private const string BaseIri = "https://example.org/test/";
    private const string Data = "https://example.org/test/data/";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Dirty_data_shows_up_as_violations_instead_of_disappearing()
    {
        await using var database = await TestDatabase.CreateAsync("dirty-data.sql", Token);
        var schema = await new SqliteSchemaReader().ReadAsync(database.AsIngested(), Token);
        var profiles = await new SqliteProfiler().ProfileAsync(database.AsIngested(), schema, Token);
        var ontology = OntologyBuilder.Build(schema, null, BaseIri);
        var mapping = MappingBuilder.Build(schema, GuidedSessionState.Start(), ontology);
        var shapes = ShapeBuilder.Build(schema, profiles, ontology);

        var asserted = await new SqliteMaterializer(new SqliteGuardedExecutor(), KnowledgeGraphSettings.Default).MaterializeAsync(database.Path, mapping, 1_000, Token);
        var outcome = await new ShaclValidator().ValidateAsync(shapes, ontology, asserted.Triples, [], Token);
        var report = QualityReportBuilder.Build(shapes, ontology, outcome.Findings, false);

        asserted.Triples.ShouldNotContain(triple => triple.Predicate.EndsWith("photo", StringComparison.Ordinal));
        asserted.Triples.ShouldContain(triple => triple.Subject == Data + "customers/2" && triple.Value.Datatype == RdfVocabulary.XsdString && triple.Value.Value == "sometime in May");
        asserted.Triples.ShouldContain(triple => triple.Subject == Data + "customers/1" && triple.Value.Value == "2024-01-05T10:30:00");
        asserted.Triples.ShouldContain(triple => triple.Subject == Data + "orders/12" && triple.Value.Value == "30" && triple.Value.Datatype == RdfVocabulary.Xsd + "integer");
        asserted.Triples.Count(triple => triple.Subject.StartsWith(Data + "notes/", StringComparison.Ordinal)).ShouldBe(3);
        report.Groups.Where(group => group.Severity == ShapeSeverity.Violation).Select(group => (group.Table, group.Column, group.Source, Row: group.Rows.Single().Key)).ShouldBe(
        [
            ("customers", "joined", ConstraintSource.DeclaredType, "2"),
            ("orders", "amount", ConstraintSource.DeclaredType, "11"),
            ("orders", "express", ConstraintSource.DeclaredType, "12"),
            ("orders", null, ConstraintSource.ForeignKey, "11"),
        ], ignoreOrder: true);
        outcome.ReportTurtle.ShouldContain("a sh:ValidationReport");
    }

    [Fact]
    public async Task A_value_from_another_value_list_is_a_violation()
    {
        var schema = await WalkthroughSchemas.ReadAsync(SampleDatabases.Chinook, Token);
        var ontology = OntologyBuilder.Build(schema, null, BaseIri);
        var constraint = new PropertyConstraint("Track.hasGenre", BaseIri + "Track.hasGenre", null, ConstraintSource.ForeignKey, ShapeSeverity.Violation, ClassIri: RdfVocabulary.SkosConcept, SchemeIri: BaseIri + "Genre");
        var shapes = new ShapeModel(BaseIri + "shapes#", [new NodeShape("Track", "Track", BaseIri + "Track", null, "Track", [constraint])]);
        static GraphTriple Fact(string subject, string predicate, string value) => new(subject, predicate, GraphTerm.Iri(value));
        IReadOnlyList<GraphTriple> data =
        [
            Fact(Data + "Track/1", RdfVocabulary.Type, BaseIri + "Track"),
            Fact(Data + "Track/1", BaseIri + "Track.hasGenre", Data + "Genre/1"),
            Fact(Data + "Genre/1", RdfVocabulary.Type, RdfVocabulary.SkosConcept),
            Fact(Data + "Genre/1", RdfVocabulary.SkosInScheme, BaseIri + "Genre"),
            Fact(Data + "Track/2", RdfVocabulary.Type, BaseIri + "Track"),
            Fact(Data + "Track/2", BaseIri + "Track.hasGenre", Data + "MediaType/1"),
            Fact(Data + "MediaType/1", RdfVocabulary.Type, RdfVocabulary.SkosConcept),
            Fact(Data + "MediaType/1", RdfVocabulary.SkosInScheme, BaseIri + "MediaType"),
        ];

        var outcome = await new ShaclValidator().ValidateAsync(shapes, ontology, data, [], Token);

        outcome.Findings.Select(finding => (finding.ConstraintId, finding.FocusNode)).ShouldBe([("Track.hasGenre", Data + "Track/2")]);
    }

    [Fact]
    public async Task Materialization_stops_at_the_limit()
    {
        var graph = await SampleKnowledgeGraph.GetAsync(SampleDatabases.Chinook);

        var result = await new SqliteMaterializer(new SqliteGuardedExecutor(), KnowledgeGraphSettings.Default)
            .MaterializeAsync(RepositoryPaths.SampleDatabase(SampleDatabases.Chinook), graph.Mapping, 500, Token);

        result.Truncated.ShouldBeTrue();
        result.Triples.Count.ShouldBe(500);
    }

    [Fact]
    public async Task Every_rule_fires_and_records_its_premises()
    {
        var (ontology, asserted) = RuleFixture.Build();
        var reasoner = new RuleReasoner();

        var result = await reasoner.ReasonAsync(ontology, asserted, 10_000, Token);

        reasoner.CountOntologyTriples(ontology).ShouldBeGreaterThan(20);
        result.Truncated.ShouldBeFalse();
        result.Inferred.Select(inference => inference.RuleId).Distinct().Order(StringComparer.Ordinal).ShouldBe([.. InferenceRules.All.Order(StringComparer.Ordinal)]);
        Has(result, Data + "x1", RdfVocabulary.Type, BaseIri + "A", InferenceRules.Domain);
        Has(result, Data + "x2", RdfVocabulary.Type, BaseIri + "B", InferenceRules.Range);
        Has(result, Data + "x2", BaseIri + "A.q", Data + "x1", InferenceRules.InverseOf);
        Has(result, Data + "x4", BaseIri + "A.p", Data + "x3", InferenceRules.InverseOfBackward);
        Has(result, BaseIri + "A.s1", RdfVocabulary.Rdfs + "subPropertyOf", BaseIri + "A.s3", InferenceRules.SubPropertyOfTransitive);
        Has(result, Data + "x1", BaseIri + "A.s2", Data + "x2", InferenceRules.SubPropertyOf);
        Has(result, Data + "a", BaseIri + "A.t", Data + "c", InferenceRules.Transitive);
        Has(result, Data + "b", BaseIri + "A.y", Data + "a", InferenceRules.Symmetric);
        Has(result, Data + "m", RdfVocabulary.Type, BaseIri + "Red", InferenceRules.HasValueClass);
        Has(result, Data + "n", BaseIri + "A.h", Data + "Color/red", InferenceRules.HasValueMember);
        Has(result, BaseIri + "DarkRed", RdfVocabulary.Rdfs + "subClassOf", BaseIri + "A", InferenceRules.SubClassOfTransitive);
        Has(result, Data + "n", RdfVocabulary.Type, BaseIri + "A", InferenceRules.SubClassOf);
        Has(result, Data + "k", RdfVocabulary.Type, BaseIri + "Red", InferenceRules.SubClassOf);
        var member = result.Inferred.Single(inference => inference.RuleId == InferenceRules.HasValueMember && inference.Triple.Subject == Data + "n");
        member.Premises.Select(premise => premise.Origin).ShouldBe([TripleOrigin.Asserted, TripleOrigin.Ontology, TripleOrigin.Ontology]);
        result.Rounds.ShouldBeGreaterThan(1);
    }

    [Fact]
    public async Task Reasoning_stops_when_the_capacity_is_used_up()
    {
        var (ontology, asserted) = RuleFixture.Build();

        var result = await new RuleReasoner().ReasonAsync(ontology, asserted, 3, Token);

        result.Truncated.ShouldBeTrue();
        result.Inferred.Count.ShouldBe(3);
    }

    [Theory]
    [InlineData(SampleDatabases.Chinook)]
    [InlineData(SampleDatabases.Northwind)]
    [InlineData(SampleDatabases.Aero)]
    public async Task The_rules_propose_exactly_the_walkthrough_metrics(string sampleId)
    {
        var schema = await WalkthroughSchemas.ReadAsync(sampleId, Token);
        var walkthrough = SampleKnowledgeGraph.Walkthrough(sampleId).StepOf(GuidedStepKind.DefineMetrics)!;

        var candidates = MetricRules.Candidates(schema, GuidedPaths.FollowWalkthrough(schema, SampleKnowledgeGraph.Walkthrough(sampleId)));

        candidates.Select(candidate => candidate.Id).ShouldBe(walkthrough.Items.Select(item => item.TargetId), ignoreOrder: true);
        candidates.ShouldAllBe(candidate => walkthrough.Items.Single(item => item.TargetId == candidate.Id).Expected.Metric!.Expression == candidate.Proposal.Expression);
    }

    [Theory]
    [InlineData(SampleDatabases.Chinook, "revenue", 2328.60, new[] { 2328.60 })]
    [InlineData(SampleDatabases.Chinook, "units-sold", 2240, new[] { 2240.0 })]
    [InlineData(SampleDatabases.Chinook, "average-order-value", 5.65, new[] { 1.04 })]
    [InlineData(SampleDatabases.Northwind, "revenue", 1265793.04, new[] { 1354458.59, 1449367.31, 64942.69 })]
    [InlineData(SampleDatabases.Northwind, "units-sold", 51317, new[] { 2155.0 })]
    [InlineData(SampleDatabases.Northwind, "average-order-value", 1525.05, new[] { 587.37 })]
    [InlineData(SampleDatabases.Aero, "on-time-performance", 80.2, new[] { 71.6 })]
    [InlineData(SampleDatabases.Aero, "load-factor", 78.6, new[] { 78.7 })]
    [InlineData(SampleDatabases.Aero, "average-delay", 13.0, new[] { 45.8 })]
    public async Task Walkthrough_metrics_and_their_alternatives_compute_the_documented_values(string sampleId, string target, double expected, double[] alternatives)
    {
        var schema = await WalkthroughSchemas.ReadAsync(sampleId, Token);
        var walkthrough = SampleKnowledgeGraph.Walkthrough(sampleId);
        var state = GuidedPaths.FollowWalkthrough(schema, walkthrough);
        var item = walkthrough.Find(GuidedStepKind.DefineMetrics, target)!;
        var access = new GuidedDataAccess(new SqliteGuardedExecutor(), SqlGuardSettings.Default, new NoScheduler());

        async Task<double> ValueOf(MetricValue metric)
        {
            var check = await MetricEvaluator.EvaluateAsync(access, RepositoryPaths.SampleDatabase(sampleId), schema, state, metric.Grain, metric.Expression, Token);
            check.Error.ShouldBeNull();
            return check.Value!.Value;
        }

        const double tolerance = 0.051;
        (await ValueOf(item.Expected.Metric!)).ShouldBe(expected, tolerance);
        var values = new List<double>();
        foreach (var alternative in item.Alternatives!)
        {
            values.Add(await ValueOf(alternative.Metric!));
        }

        values.Count.ShouldBe(alternatives.Length);
        values.Zip(alternatives).ShouldAllBe(pair => Math.Abs(pair.First - pair.Second) <= tolerance);
    }

    [Fact]
    public async Task Metric_checks_explain_failures_from_the_guard()
    {
        var schema = await WalkthroughSchemas.ReadAsync(SampleDatabases.Chinook, Token);
        var access = new GuidedDataAccess(new SqliteGuardedExecutor(), SqlGuardSettings.Default, new NoScheduler());
        var path = RepositoryPaths.SampleDatabase(SampleDatabases.Chinook);
        var state = GuidedSessionState.Start();

        (await MetricEvaluator.EvaluateAsync(access, path, schema, state, "InvoiceLine", "InvoiceLine.Quantity", Token)).Error.ShouldNotBeNull().ShouldContain("aggregate");
        (await MetricEvaluator.EvaluateAsync(access, path, schema, state, "InvoiceLine", "random() + SUM(InvoiceLine.Quantity)", Token)).Error.ShouldNotBeNull().ShouldContain("random");
        (await MetricEvaluator.EvaluateAsync(access, path, schema, state, "InvoiceLine", "MAX('a' || InvoiceLine.Quantity)", Token)).Error.ShouldNotBeNull().ShouldContain("number");
        (await MetricEvaluator.EvaluateAsync(access, path, schema, state, "InvoiceLine", "SUM(InvoiceLine.Nope)", Token)).Error.ShouldNotBeNull().ShouldContain("Unknown column");
        (await MetricEvaluator.EvaluateAsync(access, path, schema, state, "InvoiceLine", "SUM(CASE WHEN InvoiceLine.Quantity > 5 THEN 1 END)", Token)).Error.ShouldNotBeNull().ShouldContain("no value");
    }

    [Fact]
    public async Task Reads_the_values_of_small_enumerations_that_define_value_classes()
    {
        var schema = await WalkthroughSchemas.ReadAsync(SampleDatabases.Aero, Token);
        var state = GuidedPaths.FollowWalkthrough(schema, SampleKnowledgeGraph.Walkthrough(SampleDatabases.Aero));

        var members = await EnumerationMemberReader.ReadAsync(new SqliteGuardedExecutor(), RepositoryPaths.SampleDatabase(SampleDatabases.Aero), schema, state, TimeSpan.FromSeconds(2), Token);

        members.Keys.ShouldBe(["ACT_STS"]);
        members["ACT_STS"].ShouldBe([new("ACT", "Active"), new("MNT", "In maintenance"), new("RET", "Retired"), new("STO", "Stored")]);
    }

    private static void Has(ReasoningResult result, string subject, string predicate, string value, string rule) =>
        result.Inferred.ShouldContain(inference => inference.Triple == new GraphTriple(subject, predicate, GraphTerm.Iri(value)) && inference.RuleId == rule, $"{rule}: {subject} {predicate} {value}");

    private sealed class NoScheduler : IKnowledgeGraphScheduler
    {
        public bool TrySchedule(SessionId sessionId) => true;
    }
}
