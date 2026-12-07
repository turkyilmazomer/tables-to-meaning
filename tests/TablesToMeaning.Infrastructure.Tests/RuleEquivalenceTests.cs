using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Infrastructure.Semantics;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using VDS.RDF;
using VDS.RDF.Parsing;
using VDS.RDF.Query;
using VDS.RDF.Query.Datasets;

namespace TablesToMeaning.Infrastructure.Tests;

/// <summary>
/// The C# reasoner and the readable SPARQL definitions in <c>Rules/*.rq</c> give the same conclusions, rule by rule, on
/// small graphs: the data as asserted, and the data after one round of every rule (so rules that need inferred premises
/// are exercised too).
/// </summary>
public sealed class RuleEquivalenceTests
{
    /// <summary>The conclusion each rule's SELECT describes, as (subject, predicate, object) variables or IRIs.</summary>
    private static readonly Dictionary<string, (string S, string P, string O)> Conclusions = new(StringComparer.Ordinal)
    {
        [InferenceRules.SubPropertyOfTransitive] = ("p", RdfVocabulary.Rdfs + "subPropertyOf", "r"),
        [InferenceRules.SubClassOfTransitive] = ("c", RdfVocabulary.Rdfs + "subClassOf", "e"),
        [InferenceRules.SubPropertyOf] = ("s", "q", "o"),
        [InferenceRules.SubClassOf] = ("x", RdfVocabulary.Type, "d"),
        [InferenceRules.Domain] = ("x", RdfVocabulary.Type, "c"),
        [InferenceRules.Range] = ("y", RdfVocabulary.Type, "c"),
        [InferenceRules.InverseOf] = ("y", "q", "x"),
        [InferenceRules.InverseOfBackward] = ("y", "p", "x"),
        [InferenceRules.Transitive] = ("x", "p", "z"),
        [InferenceRules.Symmetric] = ("y", "p", "x"),
        [InferenceRules.HasValueMember] = ("x", "p", "v"),
        [InferenceRules.HasValueClass] = ("x", RdfVocabulary.Type, "c"),
    };

    public static TheoryData<string> Rules => [.. InferenceRules.All];

    [Theory]
    [MemberData(nameof(Rules))]
    public void The_csharp_engine_and_the_sparql_definition_agree(string ruleId)
    {
        var (ontology, asserted) = RuleFixture.Build();
        IReadOnlyList<GraphTriple> afterOneRound = [.. asserted, .. InferenceRules.All.SelectMany(rule => RuleReasoner.ApplyOnce(rule, ontology, asserted)).Distinct()];
        var fired = false;

        foreach (var graph in new[] { asserted, afterOneRound })
        {
            var csharp = RuleReasoner.ApplyOnce(ruleId, ontology, graph).ToHashSet();
            var sparql = Sparql(ruleId, ontology, graph);

            csharp.ShouldBe(sparql, ignoreOrder: true, $"{ruleId} on {graph.Count} triples");
            fired |= csharp.Count > 0;
        }

        fired.ShouldBeTrue($"{ruleId} should fire on the fixture");
    }

    [Fact]
    public void Every_rule_has_a_readable_sparql_definition()
    {
        var catalog = new SparqlRuleCatalog();

        foreach (var rule in InferenceRules.All)
        {
            var definition = catalog.Definition(rule).ShouldNotBeNull(rule);
            definition.ShouldStartWith("# ");
            new SparqlQueryParser().ParseFromString(definition).QueryType.ShouldBe(SparqlQueryType.Select);
        }

        catalog.Definition("nope").ShouldBeNull();
    }

    private static HashSet<GraphTriple> Sparql(string ruleId, OntologyModel ontology, IReadOnlyList<GraphTriple> triples)
    {
        var graph = TurtleOntologyProjector.BuildGraph(ontology);
        foreach (var triple in triples)
        {
            INode value = triple.Value.IsIri
                ? graph.CreateUriNode(UriFactory.Root.Create(triple.Value.Value))
                : graph.CreateLiteralNode(triple.Value.Value, UriFactory.Root.Create(triple.Value.Datatype!));
            graph.Assert(new Triple(graph.CreateUriNode(UriFactory.Root.Create(triple.Subject)), graph.CreateUriNode(UriFactory.Root.Create(triple.Predicate)), value));
        }

        var query = new SparqlQueryParser().ParseFromString(new SparqlRuleCatalog().Definition(ruleId)!);
        var results = (SparqlResultSet)new LeviathanQueryProcessor(new InMemoryDataset(graph)).ProcessQuery(query);
        var (s, p, o) = Conclusions[ruleId];
        return [.. results.Select(result => new GraphTriple(Iri(result, s), Iri(result, p), Term(result, o)))];
    }

    private static string Iri(ISparqlResult result, string part) =>
        part.Contains(':', StringComparison.Ordinal) ? part : ((IUriNode)result[part]).Uri.OriginalString;

    private static GraphTerm Term(ISparqlResult result, string part) => part.Contains(':', StringComparison.Ordinal)
        ? GraphTerm.Iri(part)
        : result[part] switch
        {
            IUriNode uri => GraphTerm.Iri(uri.Uri.OriginalString),
            ILiteralNode literal => GraphTerm.Literal(literal.Value, literal.DataType?.OriginalString ?? RdfVocabulary.XsdString),
            var other => throw new InvalidOperationException($"Unexpected node {other}."),
        };
}
